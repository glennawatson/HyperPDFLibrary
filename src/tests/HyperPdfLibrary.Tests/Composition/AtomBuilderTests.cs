// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks how a paragraph's text and inline objects become the pieces lines are made of.</summary>
public sealed class AtomBuilderTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 400F;

    /// <summary>The side of the inline graphics.</summary>
    private const float Side = 12F;

    /// <summary>The body text size of the hand-made styles.</summary>
    private const float BodySize = 10F;

    /// <summary>The side of the test image in pixels.</summary>
    private const int Pixels = 2;

    /// <summary>The address of the test link.</summary>
    private const string Address = "https://example.com/";

    /// <summary>Text with tabs, invisible joiners, no-break hyphens and capitals is drawn as it reads.</summary>
    /// <param name="text">The paragraph's text.</param>
    /// <param name="allCaps">Whether the text is set in capitals.</param>
    /// <param name="expected">The words expected on the page.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("a\tb", false, "a b")]
    [Arguments("wo⁠rd\r ﻿end", false, "word end")]
    [Arguments("x‑y", false, "x-y")]
    [Arguments("loud words", true, "LOUD WORDS")]
    [Arguments("​start and ­break", false, "start and break")]
    public async Task TextIsDrawnAsItReads(string text, bool allCaps, string expected)
    {
        var paragraph = PdfParagraph.Of(text) with { CharacterFormat = new() { AllCaps = allCaps } };

        await Assert.That(Words(paragraph)).IsEqualTo(expected);
    }

    /// <summary>A tab inline moves the next word along the line, and a line break inline starts a new line.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TabAndLineBreakInlinesMoveTheText()
    {
        var paragraph = PdfParagraph.Of(new PdfRun("a"), PdfTab.Instance, new PdfRun("b"), PdfLineBreak.Instance, new PdfRun("c"));

        var texts = Texts(CompositionKit.CreateCreator(false), paragraph);

        await Assert.That(texts[1].X).IsGreaterThan(texts[0].X + Side);
        await Assert.That(texts[2].Y).IsLessThan(texts[0].Y);
    }

    /// <summary>A word with a character that is not a letter is not hyphenated.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task WordsWithDigitsAreNotHyphenated()
    {
        var paragraph = PdfParagraph.Of("Some abcdefgh1jklmnopqrstuvwxyzabcdefgh words") with { Format = new() { Hyphenate = true } };
        var creator = CompositionKit.CreateCreator(false);

        var report = PdfComposer.Plan(creator, CompositionKit.Compose(creator, PageHeight, paragraph), new() { Hyphenator = new EveryPlace() }, CancellationToken.None);

        await Assert.That(report.Diagnostics).IsEmpty();
    }

    /// <summary>Superscript and subscript text is drawn smaller, above and below the baseline.</summary>
    /// <param name="script">The script.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfScript.Superscript)]
    [Arguments(PdfScript.Subscript)]
    public async Task ScriptsAreRaisedOrLowered(PdfScript script)
    {
        var paragraph = PdfParagraph.Of(new PdfRun("base"), new PdfRun("2") { Format = new() { Script = script } });

        var texts = Texts(CompositionKit.CreateCreator(false), paragraph);
        var shifted = texts.Find(static t => t.Text == "2")!;

        await Assert.That(shifted.Size).IsLessThan(texts[0].Size);
        await Assert.That(shifted.Y > texts[0].Y).IsEqualTo(script == PdfScript.Superscript);
    }

    /// <summary>Inline objects sit on the line where their alignment puts them.</summary>
    /// <param name="alignment">The alignment.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfInlineAlignment.Baseline)]
    [Arguments(PdfInlineAlignment.Middle)]
    [Arguments(PdfInlineAlignment.Top)]
    [Arguments(PdfInlineAlignment.Bottom)]
    public async Task InlineObjectsAreAligned(PdfInlineAlignment alignment)
    {
        var graphic = new PdfInlineGraphic(new Square(), Side, Side) { Alignment = alignment };
        var creator = CompositionKit.CreateCreator(false);
        var page = CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of(new PdfRun("Mark "), graphic))).Pages[0];

        var fill = page.Commands.OfType<FillCommand>().Single();
        var text = CompositionKit.TextOf(page)[0];

        var below = fill.Box.Y - text.Y;
        await Assert.That(alignment switch
        {
            PdfInlineAlignment.Baseline => below == 0F,
            PdfInlineAlignment.Bottom => below < 0F,
            PdfInlineAlignment.Top => fill.Box.Y + Side > text.Y && below < 0F,
            _ => below < 0F && fill.Box.Y + Side > text.Y,
        }).IsTrue();
    }

    /// <summary>An inline graphic that throws while it draws is reported and leaves nothing on the line.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FailingInlineGraphicsAreReported()
    {
        var creator = CompositionKit.CreateCreator(false);
        var paragraph = PdfParagraph.Of(new PdfRun("Mark "), new PdfInlineGraphic(new Failing(), Side, Side));

        var report = PdfComposer.Plan(creator, CompositionKit.Compose(creator, PageHeight, paragraph), null, CancellationToken.None);

        await Assert.That(report.Diagnostics.Single().Issue).IsEqualTo(PdfComposeIssue.ComponentFailed);
    }

    /// <summary>Described objects inside a link are tagged with their own elements and linked in a tagged document.</summary>
    /// <param name="described">Whether the objects have alternative text.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ObjectsInLinksAreTaggedAndLinked(bool described)
    {
        var creator = CompositionKit.CreateCreator(true);
        var image = creator.AddRaster(new(PdfRasterFormat.Gray8, Pixels, Pixels, new byte[Pixels * Pixels]), PdfImageOptions.Default, CancellationToken.None);
        var text = described ? "described" : null;
        PdfInline[] content =
        [
            new PdfInlineImage(image, Side, Side) { AlternativeText = text },
            new PdfInlineGraphic(new Square(), Side, Side) { AlternativeText = text },
            new PdfMath(PdfMathText.Identifier("x")) { AlternativeText = text },
        ];
        var link = new PdfHyperlink(PdfLinkTarget.ToUri(Address), content);
        var composition = CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of(new PdfRun("See "), link));

        var page = CompositionKit.Layout(composition).Pages[0];
        var (_, report) = await CompositionKit.WriteAsync(creator, composition, null);

        await Assert.That(page.Commands.OfType<LinkCommand>().Count()).IsGreaterThan(0);
        await Assert.That(report.Diagnostics.Where(static d => d.Severity == PdfComposeSeverity.Error)).IsEmpty();
    }

    /// <summary>Links and notes in a style sheet without link or note styles keep the text's own format.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LinksAndNotesWithoutTheirStylesKeepTheTextFormat()
    {
        var creator = CompositionKit.CreateCreator(false);
        var styles = new PdfStyleSheet();
        styles.Add(new(PdfStyleNames.Normal) { Character = new() { Family = PdfFontFamily.FromBundled(creator, PdfBundledFontFamily.Sans), Size = BodySize } });
        var paragraph = PdfParagraph.Of(new PdfRun("See "), PdfHyperlink.To(PdfLinkTarget.ToUri(Address), "site"), PdfFootnote.Of("note"), PdfEndnote.Of("end"));
        var composition = new PdfComposition(styles, [new PdfSection([paragraph]) { Setup = CompositionKit.CreateSetup(PageHeight) }]);

        var texts = CompositionKit.TextOf(CompositionKit.Layout(composition).Pages[0]);

        await Assert.That(texts.Find(static t => t.Text.Contains("site", StringComparison.Ordinal))!.Size).IsEqualTo(BodySize);
    }

    /// <summary>Lays a paragraph out and joins the words on its first page.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The words, joined by spaces.</returns>
    private static string Words(PdfParagraph paragraph) => string.Join(" ", Texts(CompositionKit.CreateCreator(false), paragraph).Select(static t => t.Text.Trim()));

    /// <summary>Lays a paragraph out.</summary>
    /// <param name="creator">The document.</param>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The text of the first page.</returns>
    private static List<TextCommand> Texts(PdfDocumentCreator creator, PdfParagraph paragraph) =>
        CompositionKit.TextOf(CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, paragraph)).Pages[0]);

    /// <summary>A hyphenator that allows a break after every third character.</summary>
    private sealed class EveryPlace : IPdfHyphenator
    {
        /// <summary>The number of characters between the breaks.</summary>
        private const int Every = 3;

        /// <inheritdoc/>
        public IReadOnlyList<int> FindBreaks(string word, string? language) => [.. Enumerable.Range(1, (word.Length - 1) / Every).Select(static i => i * Every)];
    }

    /// <summary>A graphic that fills its box.</summary>
    private sealed class Square : IPdfComponent
    {
        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => new(Side, Side);

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas) => canvas.FillRectangle(new(0F, 0F, Side, Side), PdfCanvasColor.Black);
    }

    /// <summary>A graphic that throws while it draws.</summary>
    private sealed class Failing : IPdfComponent
    {
        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => new(Side, Side);

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas) => throw new InvalidOperationException("broken");
    }
}
