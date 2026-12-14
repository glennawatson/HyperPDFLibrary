// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how edits survive in the trailer and the XMP packet under different document metadata rules.</summary>
public sealed class PdfDocumentMetadataEditingFuzzTests
{
    /// <summary>The number of generated metadata edits.</summary>
    private const int Samples = 20;

    /// <summary>Title, author and dates survive saving, and an explicit empty edit clears only the named value.</summary>
    [Test]
    public void EditsPreserveTheAppropriateMetadataStores() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).Sample(
            static (archive, modern, suffix) =>
            {
                using var document = archive
                    ? PdfDocumentReader.Open(PdfAFixtures.Create(modern ? PdfAFixtureLevel.A4 : PdfAFixtureLevel.A1B), null)
                    : StructureDocuments.Open(string.Empty);
                var title = string.Create(CultureInfo.InvariantCulture, $"Épreuve {suffix} & sign");
                var date = DateTimeOffset.UnixEpoch.AddDays(suffix);
                var edit = new PdfMetadataEdit { Title = title, Author = "Author", Producer = "Printer", Keywords = "ink", Creator = "Writer", Subject = "Proof", Created = date, Modified = date };
                PdfDocumentMetadataEditing.SetMetadata(document, edit);
                using var saved = PdfDocumentReader.Open(PdfCompactWriter.Save(document.Objects, PdfCompactOptions.Default), null);
                var page = PdfDocumentPages.GetPage(saved, 0);
                var info = PdfDocumentMetadata.GetInfo(saved);
                var resolved = PdfDocumentMetadata.GetResolvedInfo(saved);
                var xmp = PdfDocumentMetadata.GetXmp(saved);
                if (PdfDocumentMetadata.GetXmp(saved, page) is not null || PdfDocumentMetadata.ReadXmp(saved, page.Dictionary) is not null || resolved.Title != title
                    || resolved.Author != edit.Author || resolved.Created != date || resolved.Modified != date || (xmp?.Title == title) != archive
                    || (archive && modern ? info.Title is not null : info.Title != title))
                {
                    return false;
                }

                PdfDocumentMetadataEditing.SetMetadata(saved, new() { Title = string.Empty });
                PdfDocumentMetadataEditing.SetMetadata(saved, new());
                var after = PdfDocumentMetadata.GetResolvedInfo(saved);
                return after.Title is null && after.Author == edit.Author && after.Keywords == edit.Keywords && after.Creator == edit.Creator
                    && after.Producer == edit.Producer && after.Subject == edit.Subject && !after.IsEncrypted && after.Version is not null;
            },
            iter: Samples);

    /// <summary>Piece information permits only a modification date in a PDF/A-4 trailer's information dictionary.</summary>
    [Test]
    public void PieceInformationControlsTheTrailerDate() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(
            static (piece, suffix) =>
            {
                using var doc = PdfDocumentReader.Open(PdfAFixtures.Create(PdfAFixtureLevel.A4), null);
                var store = doc.Objects;
                var date = DateTimeOffset.UnixEpoch.AddDays(suffix);
                using (var change = PdfDocumentEditing.BeginEdit(doc, "Add print data"))
                {
                    var catalog = doc.Catalog.Clone();
                    if (piece)
                    {
                        catalog.Set(store.Names.Intern("PieceInfo"u8), PdfValue.FromDictionary(new(store)));
                    }

                    change.Replace(store.Trailer.GetRaw(KnownName.Root).AsReference(), PdfValue.FromDictionary(catalog));
                    change.SetTrailerEntry(KnownName.Info, PdfValue.FromReference(change.Add(PdfValue.FromDictionary(new(store)))));
                    change.Commit();
                }

                PdfDocumentMetadataEditing.SetMetadata(doc, new() { Modified = date });
                PdfDocumentMetadataEditing.SetMetadata(doc, new() { Subject = "Print" });
                var info = store.Trailer.GetDictionary(KnownName.Info);
                return piece ? info?.Count == 1 && PdfDocumentMetadata.GetInfo(doc).Modified == date : info is null;
            },
            iter: Samples);

    /// <summary>
    /// A packet that cannot be edited refuses the change for a claimed file and is left alone for any other. An edit that
    /// changes nothing in the packet is accepted.
    /// </summary>
    [Test]
    public void ABrokenPacketStopsOnlyAClaimedFile() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(
            static (claimed, suffix) =>
            {
                var title = string.Create(CultureInfo.InvariantCulture, $"Title {suffix}");
                using var document = PdfDocumentReader.Open(PdfAFixtures.Create(PdfAFixtureLevel.A2B), null);
                PdfDocumentMetadataEditing.SetMetadata(document, new() { Title = title });
                PdfDocumentMetadataEditing.SetMetadata(document, new() { Title = title });
                var stream = document.Catalog.GetStream(KnownName.Metadata)!;
                var packet = Encoding.UTF8.GetString(stream.DecodeToArray()).Replace("</x:xmpmeta>", "</x:broken>", StringComparison.Ordinal);
                if (!claimed)
                {
                    packet = packet.Replace("pdfaid:part", "pdfaid:none", StringComparison.Ordinal);
                }

                StoreEditing.Replace(document.Objects, document.Catalog.GetRaw(KnownName.Metadata).AsReference(), PdfValue.FromStream(new(stream.Dictionary.Clone(), Encoding.UTF8.GetBytes(packet))));
                try
                {
                    PdfDocumentMetadataEditing.SetMetadata(document, new() { Title = "Changed" });
                    return !claimed && PdfDocumentMetadata.GetInfo(document).Title == "Changed";
                }
                catch (PdfException)
                {
                    return claimed;
                }
            },
            iter: Samples);

    /// <summary>A metadata stream that is empty, or too large to decode, has no XMP.</summary>
    [Test]
    public void AnUnreadablePacketHasNoMetadata() =>
        Gen.Int[1, Samples].Sample(static length =>
        {
            var packet = new string(' ', length + Samples);
            var bytes = MiniPdf.Build(
                "<< /Type /Catalog /Pages 2 0 R /Metadata 3 0 R >>",
                "<< /Type /Pages /Count 0 /Kids [] >>",
                MiniPdf.Stream("/Type /Metadata /Subtype /XML", packet));
            using var limited = PdfDocumentReader.OpenWith(bytes, new() { MaxDecompressedBytes = length });
            using var empty = StructureDocuments.Open("/Metadata 4 0 R", MiniPdf.Stream("/Type /Metadata /Subtype /XML", string.Empty));
            return PdfDocumentMetadata.GetXmp(limited) is null && PdfDocumentMetadata.GetXmp(empty) is null;
        });
}
