// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks copying objects between documents, and collecting the objects a save writes.</summary>
public sealed class PdfObjectImporterShapeFuzzTests
{
    /// <summary>The number of generated cases.</summary>
    private const int Samples = 64;

    /// <summary>An object number that no generated file holds.</summary>
    private const int Missing = 999;

    /// <summary>Levels of arrays beyond the limit.</summary>
    private const int TooDeep = PdfLimits.MaxNesting + 4;

    /// <summary>The catalog's object number.</summary>
    private const int CatalogNumber = 1;

    /// <summary>The object that is a plain dictionary.</summary>
    private const int PlainNumber = 4;

    /// <summary>The object whose body is a reference to a missing object.</summary>
    private const int DanglingNumber = 5;

    /// <summary>The catalog entry that names the added value.</summary>
    private const string Extra = "Extra";

    /// <summary>The password of the encrypted files.</summary>
    private static readonly string Secret = TestPasswords.Create();

    /// <summary>References to missing objects, pages and page trees copy as null, and values past the limit are cut.</summary>
    [Test]
    public void UncopyableReferencesBecomeNull() =>
        Gen.Select(Gen.Int[0, DanglingNumber + 1], Gen.Bool).Sample(
            static (number, twice) =>
            {
                using var source = StoreOpening.Open(Build(), null);
                var importer = new PdfObjectImporter(new PdfDocumentBuilder(), source);
                var target = number > DanglingNumber ? Missing : number;
                importer.MapObject(new(0, 0), new(1, 0));
                importer.MapObject(new(Missing, 0), new(1, 0));
                var reference = PdfValue.FromReference(new(target, 0));
                var first = importer.Import(reference);
                var second = twice ? importer.Import(reference) : first;
                IPdfCarrySink sink = importer;
                var copied = number is CatalogNumber or PlainNumber or DanglingNumber;
                return first.IsNull != copied && second.IsNull == first.IsNull && sink.GetMapped(Missing) == 0 && importer.MappedCount <= 1;
            },
            iter: Samples);

    /// <summary>Nesting beyond the limit copies as null.</summary>
    [Test]
    public void DeepValuesAreCut() =>
        Gen.Int[TooDeep, TooDeep + TooDeep].Sample(
            static depth =>
            {
                using var source = StoreOpening.Open(Build(), null);
                var importer = new PdfObjectImporter(new PdfDocumentBuilder(), source);
                var copy = importer.Import(Nest(source, depth));
                var levels = 0;
                while (copy.AsArray() is { Count: > 0 } array)
                {
                    copy = array.GetRaw(0);
                    levels++;
                }

                return levels <= PdfLimits.MaxNesting + 1;
            },
            iter: Samples);

    /// <summary>A stream read from an encrypted or on-demand file is copied with its plain bytes.</summary>
    [Test]
    public void CopiedStreamsDoNotDependOnTheSource() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte.Array[1, DanglingNumber * DanglingNumber]).Sample(
            static (encrypted, deferred, data) =>
            {
                var options = encrypted ? PdfCompactOptions.Classic with { Encryption = new() { Algorithm = PdfEncryptionAlgorithm.Aes128, UserPassword = Secret } } : PdfCompactOptions.Classic;
                var file = WithStream(data, options);
                using PdfByteSource bytes = deferred ? new PdfPrefetcherFuzzTests.DeferredSource(file) : new MemoryPdfByteSource(file);
                using var source = StoreOpening.Open(bytes, false, new(Secret, null, PdfOpenContext.Create(PdfOpenOptions.Default), false));
                var target = new PdfDocumentBuilder();
                var copy = new PdfObjectImporter(target, source).Import(source.Catalog.GetRaw(source.Names.Intern(Extra)));
                _ = target.AddPage(new(null));
                target.CatalogEntries.Set(target.Names.Intern(Extra), copy);
                using var saved = StoreOpening.Open(target.ToArray(), null);
                return saved.Catalog.GetStream(saved.Names.Intern(Extra))!.DecodeToArray().AsSpan().SequenceEqual(data);
            },
            iter: Samples);

    /// <summary>A save that keeps unused objects leaves out old file structure and references to nothing.</summary>
    [Test]
    public void KeptObjectsExcludeOldStructure() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (encrypted, removed, streams) =>
            {
                var encrypt = PdfCompactOptions.Classic with { Encryption = new() { UserPassword = Secret } };
                var plain = streams ? PdfCompactOptions.Default : PdfCompactOptions.Classic;
                var file = WithStream([1], encrypted ? encrypt : plain);
                using var store = StoreOpening.Open(file, Secret);
                _ = StoreEditing.Add(store, PdfValue.FromArray(new(store, [PdfValue.FromReference(new(Missing, 0))])));
                _ = StoreEditing.Add(store, PdfValue.FromReference(new(Missing, 0)));
                var linearized = new PdfDictionary(store, 1);
                linearized.Set(store.Names.Intern("Linearized"u8), PdfValue.FromInteger(1));
                _ = StoreEditing.Add(store, PdfValue.FromDictionary(linearized));
                _ = StoreEditing.Add(store, Nest(store, PdfLimits.MaxNesting));
                var saved = PdfCompactWriter.Save(store, PdfCompactOptions.Classic with { KeepUnreferenced = true, RemoveEncryption = removed });
                using var reopened = StoreOpening.Open(saved, Secret);
                return saved.AsSpan().IndexOf("/Linearized"u8) < 0 && reopened.Size > 1;
            },
            iter: Samples);

    /// <summary>A value that nests past the limit is refused when saved.</summary>
    [Test]
    public void DeepValuesAreRefusedBySaving() =>
        Gen.Int[TooDeep, TooDeep + TooDeep].Sample(
            static depth =>
            {
                using var store = StoreOpening.Open(Build(), null);
                var catalog = store.Catalog.Clone();
                catalog.Set(store.Names.Intern(Extra), Nest(store, depth));
                StoreEditing.Replace(store, new(1, 0), PdfValue.FromDictionary(catalog));
                try
                {
                    _ = PdfCompactWriter.Save(store, PdfCompactOptions.Classic);
                    return false;
                }
                catch (PdfException exception)
                {
                    return exception.Error == PdfError.Format;
                }
            },
            iter: Samples);

    /// <summary>Nests an integer in arrays.</summary>
    /// <param name="store">The owner.</param>
    /// <param name="depth">The number of arrays.</param>
    /// <returns>The value.</returns>
    private static PdfValue Nest(PdfObjectStore store, int depth)
    {
        var value = PdfValue.FromInteger(0);
        for (var i = 0; i < depth; i++)
        {
            value = PdfValue.FromArray(new(store, [value]));
        }

        return value;
    }

    /// <summary>Builds a one page file with a plain object and a dangling reference.</summary>
    /// <returns>The file.</returns>
    private static byte[] Build() => MiniPdf.Build(
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] >>",
        "<< /Kind /Plain >>",
        "999 0 R");

    /// <summary>Builds a file whose catalog names a stream.</summary>
    /// <param name="data">The stream bytes.</param>
    /// <param name="options">How to write it.</param>
    /// <returns>The file.</returns>
    private static byte[] WithStream(byte[] data, in PdfCompactOptions options)
    {
        using var store = StoreOpening.Open(TestPdf.Create(1), null);
        var id = StoreEditing.Add(store, PdfValue.FromStream(new(new(store, 0), data)));
        var catalog = store.Catalog.Clone();
        catalog.Set(store.Names.Intern(Extra), PdfValue.FromReference(id));
        StoreEditing.Replace(store, store.Trailer.GetRaw(KnownName.Root).AsReference(), PdfValue.FromDictionary(catalog));
        return PdfCompactWriter.Save(store, options);
    }
}
