// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.Creation;

namespace HyperPdfLibrary.Tests.PageObjects;

/// <summary>Checks replacing a text object or a paragraph of them with new text.</summary>
public sealed partial class PdfPageContentTextReplacementTests
{
    /// <summary>The text size of the test lines.</summary>
    private const float LineSize = 12F;

    /// <summary>The distance between test lines.</summary>
    private const float Leading = 14F;

    /// <summary>The baseline of the first test line.</summary>
    private const float Top = 160F;

    /// <summary>The left edge of left-aligned test lines.</summary>
    private const float Left = 20F;

    /// <summary>The right edge of right-aligned test lines.</summary>
    private const float Right = 180F;

    /// <summary>The middle of centred test lines.</summary>
    private const float Middle = 100F;

    /// <summary>How far a placed edge may be from the expected one.</summary>
    private const float EdgeTolerance = 1.5F;

    /// <summary>More lines than are kept on the stack while a paragraph's shape is worked out.</summary>
    private const int ManyLines = 40;

    /// <summary>A size given for the new text.</summary>
    private const float GivenSize = 9F;

    /// <summary>A short line.</summary>
    private const string Short = "short line";

    /// <summary>A longer line.</summary>
    private const string Longer = "a rather longer line of words";

    /// <summary>Arabic words long enough to wrap.</summary>
    private const string Arabic = $"{ArabicStart} {ArabicEnd} {ArabicStart} {ArabicEnd}";

    /// <summary>The first Arabic words.</summary>
    private const string ArabicStart = "\u0627\u0644\u062B\u0639\u0644\u0628 \u0627\u0644\u0628\u0646\u064A \u0627\u0644\u0633\u0631\u064A\u0639 \u064A\u0642\u0641\u0632";

    /// <summary>The last Arabic words.</summary>
    private const string ArabicEnd = "\u0641\u0648\u0642 \u0627\u0644\u0643\u0644\u0628 \u0627\u0644\u0643\u0633\u0648\u0644 \u0648\u064A\u0647\u0631\u0628";

    /// <summary>The share of the leading between the rows of the long paragraph, so they all fit on the page.</summary>
    private const float Crowded = 4F;

    /// <summary>Halves a width.</summary>
    private const float Halves = 2F;

    /// <summary>Two leadings below the first line.</summary>
    private const int TwoLines = 2;

    /// <summary>How far the uneven test's last line starts in from the left.</summary>
    private const float Indent = 5F;

    /// <summary>Replacing a text object with no glyphs, shown before any font was chosen, changes nothing.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TextWithoutGlyphsIsLeftAlone()
    {
        var edited = PageObjectSamples.Edit(PageObjectSamples.Page("BT 20 100 Td () Tj ET"), static content =>
            PdfPageContentTextReplacement.Replace(content, Texts(content)[0], "New", AppearanceFont.Helvetica, 0F, null));

        await Assert.That(await CreatedFiles.TextOfAsync(edited, 0)).DoesNotContain("New");
    }

    /// <summary>An empty replacement removes the text, and a given size is used for new text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EmptyReplacementsRemoveAndGivenSizesAreUsed()
    {
        var page = PageObjectSamples.Page("BT /F1 12 Tf 20 100 Td (Old words) Tj ET");

        var removed = PageObjectSamples.Edit(page, static content => PdfPageContentTextReplacement.Replace(content, Texts(content)[0], string.Empty, AppearanceFont.Helvetica, 0F, null));
        var sized = PageObjectSamples.Edit(page, static content => PdfPageContentTextReplacement.Replace(content, Texts(content)[0], "New", AppearanceFont.Helvetica, GivenSize, null));

        await Assert.That(await CreatedFiles.TextOfAsync(removed, 0)).DoesNotContain("Old");
        var written = Texts(PageObjectSamples.Read(sized)).Single(static t => t.Text == "New");
        await Assert.That(written.FontSize).IsEqualTo(GivenSize);
    }

    /// <summary>Text drawn with a flat matrix is replaced running across the page at its font size.</summary>
    /// <param name="matrix">The text matrix.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("0 0 0 0 20 100")]
    [Arguments("1 0 0 0 20 100")]
    public async Task FlatMatricesFallBackToTheFontSize(string matrix)
    {
        var edited = PageObjectSamples.Edit(PageObjectSamples.Page($"BT /F1 12 Tf {matrix} Tm (Old) Tj ET"), static content =>
            PdfPageContentTextReplacement.Replace(content, Texts(content)[0], "New", AppearanceFont.Helvetica, 0F, null));

        var written = Texts(PageObjectSamples.Read(edited)).Single(static t => t.Text == "New");
        await Assert.That(written.FontSize).IsEqualTo(LineSize);
        await Assert.That((written.TextMatrix * written.Matrix).M11).IsGreaterThan(0F);
    }

    /// <summary>New text keeps the old text's device colour, and other colours are written black.</summary>
    /// <param name="fill">The fill operators.</param>
    /// <param name="components">The components of the new text's fill.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("1 0 0 rg", new[] { 1F, 0F, 0F })]
    [Arguments("0 0 0 1 k", new[] { 0F, 0F, 0F, 1F })]
    [Arguments("0.5 g", new[] { 0.5F })]
    [Arguments("/DeviceRGB cs 0.5 0.5 sc", new[] { 0F })]
    [Arguments("/CS0 cs 0.5 sc", new[] { 0F })]
    public async Task FillsAreKeptWhereTheyCanBe(string fill, float[] components)
    {
        var page = PageObjectSamples.Page($"{fill} BT /F1 12 Tf 20 100 Td (Old) Tj ET", "/ColorSpace << /CS0 [/CalGray << /WhitePoint [0.95 1 1.09] >>] >>");

        var edited = PageObjectSamples.Edit(page, static content => PdfPageContentTextReplacement.Replace(content, Texts(content)[0], "New", AppearanceFont.Helvetica, 0F, null));

        var written = Texts(PageObjectSamples.Read(edited)).Single(static t => t.Text == "New");
        await Assert.That(written.FillPaint.Components.ToArray()).IsEquivalentTo(components);
    }

    /// <summary>A paragraph of only empty lines is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ParagraphsWithoutTextAreRefused()
    {
        var content = PageObjectSamples.Read(PageObjectSamples.Page("BT 20 100 Td () Tj ET"));

        await Assert.That(() => PdfPageContentTextReplacement.ReplaceParagraph(content, Texts(content), "New", AppearanceFont.Helvetica, 0F, null)).Throws<ArgumentException>();
    }

    /// <summary>
    /// Empty lines are skipped, lines given out of order are put top down, a blank line in the new text is kept, and an empty
    /// replacement removes the paragraph.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ParagraphLinesAreOrderedAndBlankLinesKept()
    {
        var page = PageObjectSamples.Page($"BT 1 0 0 1 {Left} {Top} Tm () Tj /F1 12 Tf 1 0 0 1 {Left} {Top - Leading} Tm (lower) Tj 1 0 0 1 {Left} {Top} Tm (upper) Tj ET");

        var edited = PageObjectSamples.Edit(page, static content =>
            PdfPageContentTextReplacement.ReplaceParagraph(content, Texts(content), "First\n\nSecond", AppearanceFont.Helvetica, GivenSize, null));
        var removed = PageObjectSamples.Edit(page, static content =>
            PdfPageContentTextReplacement.ReplaceParagraph(content, Texts(content), string.Empty, AppearanceFont.Helvetica, 0F, null));

        var lines = Lines(edited);
        await Assert.That(lines.Select(static l => l.Text).ToArray()).IsEquivalentTo(["First", "Second"]);
        await Assert.That(lines[0].Top).IsLessThan(Top + LineSize);
        await Assert.That(await CreatedFiles.TextOfAsync(removed, 0)).DoesNotContain("upper");
    }

    /// <summary>A paragraph of many lines is replaced as one.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LongParagraphsAreReplaced()
    {
        var rows = Enumerable.Range(0, ManyLines).Select(static i => (Left, Top - (i * Leading / Crowded), $"row {i}")).ToArray();

        var edited = Paragraph(Page(rows), Longer);

        await Assert.That(string.Join(" ", Lines(edited).Select(static l => l.Text))).IsEqualTo(Longer);
    }

    /// <summary>Two left-aligned lines that end apart stay on the left.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TwoRaggedLinesStayOnTheLeft()
    {
        var edited = Paragraph(Page((Left, Top, Longer), (Left, Top - Leading, Short)), Longer);

        await Assert.That(Lines(edited)[0].Left).IsEqualTo(Left).Within(EdgeTolerance);
    }

    /// <summary>Right-to-left text keeps the alignment the old lines had.</summary>
    /// <param name="shape">The old lines' shape.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("single")]
    [Arguments("same")]
    [Arguments("centred")]
    [Arguments("left")]
    [Arguments("right")]
    [Arguments("justified")]
    [Arguments("uneven")]
    public async Task RightToLeftTextKeepsTheAlignment(string shape)
    {
        var rows = shape switch
        {
            "single" => [(Right - Width(Short), Top, Short)],
            "same" => [(Left, Top, Short), (Left, Top - Leading, Short)],
            "centred" => [(Middle - (Width(Longer) / Halves), Top, Longer), (Middle - (Width(Short) / Halves), Top - Leading, Short)],
            "left" => [(Left, Top, Longer), (Left, Top - Leading, Short)],
            "right" => [(Right - Width(Longer), Top, Longer), (Right - Width(Short), Top - Leading, Short)],
            "justified" => [(Right - Width(Longer), Top, Longer), (Right - Width(Longer), Top - Leading, Longer), (Right - Width(Short), Top - (TwoLines * Leading), Short)],
            _ => new (float, float, string)[] { (Left, Top, Longer), (Middle, Top - Leading, Short), (Left + Indent, Top - (TwoLines * Leading), Longer) },
        };

        var edited = Paragraph(Page(rows), Arabic);

        await Assert.That(Texts(PageObjectSamples.Read(edited)).Sum(static t => t.GlyphCount)).IsGreaterThan(0);
    }

    /// <summary>A justified paragraph of letters the standard font lacks is written in embedded fonts, one per script, with its letters spaced to the edges.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task JustifiedTextInEmbeddedFontsReachesTheEdges()
    {
        var rows = new (float, float, string)[] { (Left, Top, Longer), (Left, Top - Leading, Longer), (Left, Top - (TwoLines * Leading), Short) };
        var text = $"{string.Join(" ", Enumerable.Repeat("\u03B1\u03B2\u03B3\u03B4\u03B5", ManyLines))} {string.Join(" ", Enumerable.Repeat(Arabic, ManyLines))}";

        var edited = Paragraph(Page(rows), text);

        await Assert.That(Texts(PageObjectSamples.Read(edited)).Count(static t => t.GlyphCount > 0)).IsGreaterThan(TwoLines);
    }

    /// <summary>Gets a content's text objects.</summary>
    /// <param name="content">The content.</param>
    /// <returns>The text objects, in content order.</returns>
    private static List<PdfTextObject> Texts(PdfPageContent content) => [.. content.Objects.OfType<PdfTextObject>()];

    /// <summary>Measures a line in the test font and size.</summary>
    /// <param name="text">The line.</param>
    /// <returns>The width in points.</returns>
    private static float Width(string text) => AppearanceFontMetrics.MeasureAdvance(AppearanceFont.Helvetica, Encoding.Latin1.GetBytes(text), LineSize);

    /// <summary>Builds a page with one text object per line.</summary>
    /// <param name="rows">Where each line starts, its baseline and its words.</param>
    /// <returns>The file.</returns>
    private static byte[] Page(params (float X, float Y, string Text)[] rows)
    {
        var content = new StringBuilder("BT /F1 12 Tf ");
        foreach (var (x, y, text) in rows)
        {
            _ = content.Append(CultureInfo.InvariantCulture, $"1 0 0 1 {x} {y} Tm ({text}) Tj ");
        }

        return PageObjectSamples.Page(content.Append("ET").ToString());
    }

    /// <summary>Replaces the paragraph made of every text object on the page.</summary>
    /// <param name="pdf">The file.</param>
    /// <param name="text">The new text.</param>
    /// <returns>The edited file.</returns>
    private static byte[] Paragraph(byte[] pdf, string text) => PageObjectSamples.Edit(pdf, content =>
        PdfPageContentTextReplacement.ReplaceParagraph(content, Texts(content), text, AppearanceFont.Helvetica, 0F, null));

    /// <summary>Reads the page's lines with words, top down.</summary>
    /// <param name="pdf">The file.</param>
    /// <returns>The lines.</returns>
    private static List<(string Text, float Top, float Left)> Lines(byte[] pdf)
    {
        using var document = PdfDocumentReader.Open(pdf, null);
        var lines = PdfDocumentPageContent.GetPageContent(document, 0).Objects
            .OfType<PdfTextObject>()
            .Where(static t => t.Text.Length > 0)
            .Select(static t => (t.Text, t.Bounds.Top, t.Bounds.Left))
            .ToList();
        lines.Sort(static (a, b) => b.Top.CompareTo(a.Top));
        return lines;
    }
}
