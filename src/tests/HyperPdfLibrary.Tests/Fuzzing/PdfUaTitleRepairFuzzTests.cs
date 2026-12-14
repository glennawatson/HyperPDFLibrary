// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PdfUa;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Accessibility;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks when an Info title can be copied into the catalog's XMP metadata stream.</summary>
public sealed class PdfUaTitleRepairFuzzTests
{
    /// <summary>The number of title strings to exercise for each kind of metadata.</summary>
    private const int Samples = 12;

    /// <summary>A title is copied only when the Info dictionary supplies text and the metadata stream can be edited.</summary>
    /// <param name="metadata">How the metadata is stored.</param>
    /// <param name="info">The Info object's title entry.</param>
    /// <param name="changed">Whether a repair is possible.</param>
    [Test]
    [Arguments("/Metadata 5 0 R", "/Title (Title)", true)]
    [Arguments("/Metadata 5 0 R", "/Title ( )", false)]
    [Arguments("/Metadata 5 0 R", "", false)]
    [Arguments("/Metadata 5 0 R", null, false)]
    [Arguments("/Metadata 6 0 R", "/Title (Title)", false)]
    [Arguments("", "/Title (Title)", false)]
    [Arguments("/Metadata 4 0 R", "/Title (Title)", false)]
    [Arguments("/Metadata << >>", "/Title (Title)", false)]
    public void TitleRequiresBothSourceTextAndAStream(string metadata, string? info, bool changed) =>
        Gen.UInt.Sample(
            id =>
            {
                var title = string.Create(CultureInfo.InvariantCulture, $"Book {id}");
                var entry = info?.Replace("(Title)", $"({title})", StringComparison.Ordinal);
                var bytes = MiniPdf.BuildWithTrailer(
                    info is null ? string.Empty : "/Info 4 0 R",
                    $"<< /Type /Catalog /Pages 2 0 R {metadata} >>",
                    "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 20 20] >>",
                    $"<< {entry} >>",
                    MiniPdf.Stream("/Subtype /XML /Type /Metadata", AccessibilityPdfs.Packet(1, false)),
                    MiniPdf.Stream("/Subtype /XML /Type /Metadata", "<unclosed>"));
                using var document = PdfDocumentReader.Open(bytes, null);
                using var transaction = StoreTransactions.BeginTransaction(document.Objects, "Copy document title");
                PdfUaTitleRepair.Repair(document, transaction);
                var written = transaction.ChangedCount;
                transaction.Commit();
                using var again = StoreTransactions.BeginTransaction(document.Objects, "Check the repaired title");
                PdfUaTitleRepair.Repair(document, again);
                if (again.ChangedCount != 0)
                {
                    return false;
                }

                return changed
                    ? written == 1 && PdfDocumentMetadata.GetXmp(document)?.Title == title
                    : written == 0;
            },
            iter: Samples);
}
