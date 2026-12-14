// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>Flows that use a caller's own font through <see cref="PdfDocumentCreator.CreateFlowOptions(PdfFontSource, PdfFontSource)"/>.</summary>
public sealed class BrandFontFlowTests
{
    /// <summary>The family name of the test brand font.</summary>
    private const string BrandFamily = "Brand Test Sans";

    /// <summary>The PostScript name the test brand font gets from its family.</summary>
    private const string BrandPostScript = "BrandTestSans";

    /// <summary>The faces the brand report embeds: regular and bold.</summary>
    private const int BrandFaces = 2;

    /// <summary>The width of the test pages.</summary>
    private const float PageWidth = 300F;

    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 400F;

    /// <summary>The page margin.</summary>
    private const float Margin = 30F;

    /// <summary>The number of body words, enough for more than one page.</summary>
    private const int BodyWords = 500;

    /// <summary>The OS/2 <c>fsType</c> value of a restricted licence.</summary>
    private const int RestrictedLicence = 0x0002;

    /// <summary>The OS/2 <c>fsType</c> bit that forbids subsetting.</summary>
    private const int NoSubsetting = 0x0100;

    /// <summary>The brand font draws headings and body text, both embedded and cut down, and the text reads back after a page break.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BrandFontDrawsHeadingsAndBody()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var regular = PdfFontSource.OpenOrThrow(TestFont.Create(0, BrandFamily, false));
        var bold = PdfFontSource.OpenOrThrow(TestFont.Create(0, BrandFamily, true));
        var options = creator.CreateFlowOptions(regular, bold) with { PageWidth = PageWidth, PageHeight = PageHeight, Margin = Margin };
        var pages = PdfTextFlow.Add(creator, [new PdfFlowHeading(1, "Brand heading"), new PdfFlowParagraph(Words(BodyWords))], options, CancellationToken.None);
        var pdf = creator.ToArray();

        await Assert.That(pages).IsGreaterThan(1);
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, 0)).Contains("Brand heading");
        await Assert.That(await CreatedFiles.TextOfAsync(pdf, pages - 1)).Contains($"word{BodyWords - 1:D3}");
        var fonts = BrandFonts(pdf);
        var original = TestFont.Create(0, BrandFamily, false).Length;
        await Assert.That(fonts.Length).IsEqualTo(BrandFaces);
        await Assert.That(Array.TrueForAll(fonts, file => file.Data.Length < original)).IsTrue();
    }

    /// <summary>A character the brand font lacks is drawn with the bundled sans-serif face instead of dropping out.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MissingGlyphsFallBackToBundledSans()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var regular = PdfFontSource.OpenOrThrow(TestFont.Create(0, BrandFamily, false));
        await Assert.That(regular.HasGlyph('€')).IsFalse();

        _ = PdfTextFlow.Add(creator, [new PdfFlowParagraph("Total €42")], creator.CreateFlowOptions(regular, regular), CancellationToken.None);
        var pdf = creator.ToArray();

        await Assert.That(await CreatedFiles.TextOfAsync(pdf, 0)).Contains("Total €42");
        var fonts = FontNames(pdf, 0);
        await Assert.That(Array.Exists(fonts, static name => name.Contains("Arimo", StringComparison.Ordinal))).IsTrue().Because(string.Join(", ", fonts));
    }

    /// <summary>A font whose licence forbids subsetting is embedded whole, and one whose licence forbids embedding is refused with a plain reason.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LicenceDecidesEmbedding()
    {
        var whole = PdfFontSource.OpenOrThrow(TestFont.Create(NoSubsetting, BrandFamily, false));
        var restricted = PdfFontSource.Open(TestFont.Create(RestrictedLicence, BrandFamily, false));

        await Assert.That(whole.CanSubset).IsFalse();
        await Assert.That(restricted.IsEmbeddable).IsFalse();
        await Assert.That(restricted.Refusal).Contains("licence");
        var error = await Assert.That(static () => PdfFontSource.OpenOrThrow(TestFont.Create(RestrictedLicence, BrandFamily, false))).Throws<PdfException>();
        await Assert.That(error!.Error).IsEqualTo(PdfError.FontRefused);

        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        _ = PdfTextFlow.Add(creator, [new PdfFlowParagraph("Whole font")], creator.CreateFlowOptions(whole, whole), CancellationToken.None);
        var brand = BrandFonts(creator.ToArray());
        var subsetCreator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var subsettable = PdfFontSource.OpenOrThrow(TestFont.Create(0, BrandFamily, false));
        _ = PdfTextFlow.Add(subsetCreator, [new PdfFlowParagraph("Whole font")], subsetCreator.CreateFlowOptions(subsettable, subsettable), CancellationToken.None);
        var subset = BrandFonts(subsetCreator.ToArray());

        await Assert.That(brand.Length).IsEqualTo(1);
        await Assert.That(subset.Length).IsEqualTo(1);
        await Assert.That(brand[0].Data.Length).IsGreaterThan(subset[0].Data.Length);
    }

    /// <summary><see cref="PdfFontSource.OpenStyle"/> finds the face with the requested style, or explains that there is none.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OpenStyleMatchesTheFace()
    {
        var boldFile = TestFont.Create(0, BrandFamily, true);
        var bold = PdfFontSource.OpenStyle(boldFile, true, false);
        var italic = PdfFontSource.OpenStyle(boldFile, false, true);
        var restricted = PdfFontSource.OpenStyle(TestFont.Create(RestrictedLicence, BrandFamily, false), false, false);

        await Assert.That(bold.Source?.IsBold).IsTrue();
        await Assert.That(italic.IsEmbeddable).IsFalse();
        await Assert.That(italic.Refusal).IsEqualTo("The font file has no italic face.");
        await Assert.That(restricted.Refusal).StartsWith("The font file has no embeddable regular face.");
    }

    /// <summary>Gets the embedded brand font files the first page uses.</summary>
    /// <param name="pdf">The document.</param>
    /// <returns>The font files whose names come from the brand family.</returns>
    private static PdfExtractedFile[] BrandFonts(byte[] pdf)
    {
        using var page = new RenderTestPage(pdf);
        return Array.FindAll(PdfFontExtraction.GetFonts(page.Document, 0), static file => file.Name.Contains(BrandPostScript, StringComparison.Ordinal));
    }

    /// <summary>Gets the names of the embedded fonts a page uses.</summary>
    /// <param name="pdf">The document.</param>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <returns>The names.</returns>
    private static string[] FontNames(byte[] pdf, int pageIndex)
    {
        using var page = new RenderTestPage(pdf);
        return [.. PdfFontExtraction.GetFonts(page.Document, pageIndex).Select(static file => file.Name)];
    }

    /// <summary>Makes body text of numbered words.</summary>
    /// <param name="count">The number of words.</param>
    /// <returns>The text.</returns>
    private static string Words(int count) => string.Join(' ', Enumerable.Range(0, count).Select(static i => $"word{i:D3}"));
}
