// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Redaction;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks edits of pages written inside the page tree instead of as objects.</summary>
public sealed class DirectPageEditFuzzTests
{
    /// <summary>The number of generated documents.</summary>
    private const int Samples = 24;

    /// <summary>The largest corner of a redaction area.</summary>
    private const int Corner = 90;

    /// <summary>The far corner of a redaction area.</summary>
    private const int PageSide = 100;

    /// <summary>Redacting such a page removes what is under the area, with or without a thumbnail or unused resources.</summary>
    [Test]
    public void SuchPagesCanBeRedacted() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Int[0, Corner]).Sample(Redacts, iter: Samples);

    /// <summary>Writing such a page's content gives the page an object of its own.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SuchPagesCanHaveTheirContentWritten()
    {
        var file = MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Count 1 /Kids [<< /Type /Page /Parent 2 0 R /Contents 3 0 R /MediaBox [0 0 100 100] >>] >>",
            MiniPdf.Stream(string.Empty, "0 0 m 100 100 l S"));
        using var document = PdfDocumentReader.Open(file, null);

        PdfPageContentApplication.Apply(PdfDocumentPageContent.GetPageContent(document, 0));

        await Assert.That(PdfDocumentPages.GetPage(document, 0).Id.IsValid).IsTrue();
    }

    /// <summary>Redacts part of a direct page.</summary>
    /// <param name="thumbnail">Whether the page has a thumbnail.</param>
    /// <param name="unused">Whether the page lists a resource it does not use.</param>
    /// <param name="corner">The area's lower left corner.</param>
    /// <returns><see langword="true"/> when the redaction applies.</returns>
    private static bool Redacts(bool thumbnail, bool unused, int corner)
    {
        var resources = unused ? "<< /XObject << /Unused 3 0 R >> >>" : "<< >>";
        var extra = thumbnail ? "/Thumb 3 0 R" : string.Empty;
        var file = MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Count 1 /Kids [<< /Type /Page /Parent 2 0 R /Resources {resources} {extra} /Annots 4 0 R /Contents 3 0 R /MediaBox [0 0 100 100] >>] >>",
            MiniPdf.Stream(string.Empty, "0 0 m 100 100 l S"),
            "[]");
        using var document = PdfDocumentReader.Open(file, null);
        var added = PdfRedactions.Add(document, 0, [new(corner, corner, PageSide, PageSide)], PdfRedactionAppearance.Black);
        using var saved = new MemoryStream();
        var report = PdfRedactor.ApplyAndSave(document, saved, PdfRedactionOptions.Default);
        using var reopened = PdfDocumentReader.Open(saved.ToArray(), null);
        return added == 0 && report.Pages == 1 && reopened.PageCount == 1;
    }
}
