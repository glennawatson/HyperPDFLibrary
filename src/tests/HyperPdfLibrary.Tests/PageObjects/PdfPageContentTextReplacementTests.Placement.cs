// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;

namespace HyperPdfLibrary.Tests.PageObjects;

/// <summary>Checks how replaced lines are placed: telling a justified paragraph, and spacing out the lines of one.</summary>
public sealed partial class PdfPageContentTextReplacementTests
{
    /// <summary>The width lines are set in by the placement tests.</summary>
    private const float SpanWidth = 100F;

    /// <summary>The width of a line as written in the placement tests, short of the span.</summary>
    private const float WrittenWidth = 60F;

    /// <summary>A paragraph is justified only with three lines or more whose edges line up, in either direction.</summary>
    /// <param name="starts">Where each line starts.</param>
    /// <param name="ends">Where each line ends.</param>
    /// <param name="rightToLeft">Whether the paragraph reads right to left.</param>
    /// <param name="expected">Whether it is justified.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(new[] { 0F, 0F }, new[] { 90F, 90F }, false, false)]
    [Arguments(new[] { 100F, 100F, 80F }, new[] { 0F, 0F, 0F }, true, true)]
    [Arguments(new[] { 100F, 150F, 80F }, new[] { 0F, 0F, 0F }, true, false)]
    [Arguments(new[] { 100F, 100F, 80F }, new[] { 0F, 0F, 50F }, true, false)]
    public async Task JustifiedParagraphsAreTold(float[] starts, float[] ends, bool rightToLeft, bool expected) =>
        await Assert.That(PdfPageContentTextReplacement.IsJustified(starts, ends, LineSize, rightToLeft)).IsEqualTo(expected);

    /// <summary>A justified line widens its spaces in the standard font, and its letters in an embedded font or when it has no spaces.</summary>
    /// <param name="text">The line.</param>
    /// <param name="embedded">Whether it is in an embedded font.</param>
    /// <param name="spacesWiden">Whether the spaces take the extra room.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("a b", false, true)]
    [Arguments("ab", false, false)]
    [Arguments("a b", true, false)]
    public async Task JustifiedLinesAreSpacedOut(string text, bool embedded, bool spacesWiden)
    {
        var placement = PdfPageContentTextReplacement.Place(Shape(false), new(text, false), 0, WrittenWidth, embedded);

        await Assert.That(placement.WordSpacing > 0F).IsEqualTo(spacesWiden);
        await Assert.That(placement.CharacterSpacing > 0F).IsEqualTo(!spacesWiden);
    }

    /// <summary>A right-to-left justified line with spaces widens them, and one with none and no width is left as it is.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RightToLeftLinesAreSpacedOrLeft()
    {
        var spaced = PdfPageContentTextReplacement.Place(Shape(true), new("a b", false), 0, WrittenWidth, true);
        var empty = PdfPageContentTextReplacement.PlaceRightToLeft(new(0F, SpanWidth), new(Vector2.Zero, Vector2.UnitX, 0F, 0F), 0);

        await Assert.That(spaced.WordSpacing).IsGreaterThan(0F);
        await Assert.That(empty.Stretch).IsEqualTo(1F);
    }

    /// <summary>A line of one word that a long next word pushes off a justified paragraph's line has its letters spaced out.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OneWordLinesAreSpacedByLetter()
    {
        var rows = new (float, float, string)[] { (Left, Top, Longer), (Left, Top - Leading, Longer), (Left, Top - (TwoLines * Leading), Short) };

        var edited = Paragraph(Page(rows), $"aaaaaaaaaa {new string('b', ManyLines)} c");

        await Assert.That(PdfPageContentText(edited)).Contains(" Tc");
    }

    /// <summary>Lines whose letters need different embedded fonts each finish the font of the lines before them.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LinesInDifferentEmbeddedFontsAreWritten()
    {
        var greek = string.Join(" ", Enumerable.Repeat("αβγ", TwoLines));
        var emoji = string.Join(" ", Enumerable.Repeat("\U0001F600", TwoLines));

        var fallback = PdfBundledFonts.OpenOrThrow(PdfBundledFontFamily.Emoji, false, false);

        var edited = PageObjectSamples.Edit(Page((Left, Top, Longer)), content =>
            PdfPageContentTextReplacement.ReplaceParagraph(content, Texts(content), $"{greek}\n{emoji}\n{greek}", AppearanceFont.Helvetica, 0F, fallback));

        await Assert.That(Texts(PageObjectSamples.Read(edited)).Count(static t => t.GlyphCount > 0)).IsGreaterThan(TwoLines);
    }

    /// <summary>Makes the shape of a justified paragraph with one span for every line.</summary>
    /// <param name="rightToLeft">Whether the paragraph reads right to left.</param>
    /// <returns>The shape.</returns>
    private static PdfPageContentTextReplacement.ParagraphShape Shape(bool rightToLeft) =>
        new(Vector2.UnitX, PdfPageContentTextReplacement.LineAlignment.Justified, rightToLeft, LineSize, 0F, new(0F, SpanWidth), new(0F, SpanWidth));

    /// <summary>Gets the decoded content of the first page of a file.</summary>
    /// <param name="pdf">The file.</param>
    /// <returns>The content operators.</returns>
    private static string PdfPageContentText(byte[] pdf)
    {
        using var document = PdfDocumentReader.Open(pdf, null);
        var page = PdfDocumentPages.GetPage(document, 0).Dictionary;
        var text = new StringBuilder();
        if (page.GetStream(KnownName.Contents) is { } stream)
        {
            return Encoding.Latin1.GetString(stream.DecodeToArray());
        }

        var parts = page.GetArray(KnownName.Contents)!;
        for (var i = 0; i < parts.Count; i++)
        {
            _ = text.Append(Encoding.Latin1.GetString(parts.Get(i).AsStream()!.DecodeToArray()));
        }

        return text.ToString();
    }
}
