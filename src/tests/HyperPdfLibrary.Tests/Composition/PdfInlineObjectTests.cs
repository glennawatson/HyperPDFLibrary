// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks endnotes, formulas, inline graphics and custom blocks in the flow of text.</summary>
public sealed class PdfInlineObjectTests
{
    /// <summary>The height of a page tall enough for every test's text.</summary>
    private const float PageHeight = 500F;

    /// <summary>The text of the first endnote.</summary>
    private const string SourceOne = "Source one.";

    /// <summary>The side of the test graphic.</summary>
    private const float GraphicSide = 30F;

    /// <summary>The height of the test custom block.</summary>
    private const float BlockHeight = 40F;

    /// <summary>Endnotes are numbered where they are cited and listed at the end of the document.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EndnotesAreListedAtTheEnd()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(
            creator,
            PageHeight,
            PdfParagraph.Of(new PdfRun("First claim"), PdfEndnote.Of(SourceOne), new PdfRun(" and second"), PdfEndnote.Of("Source two.")),
            PdfParagraph.Of("Closing words."));

        var (pdf, report) = await CompositionKit.WriteAsync(creator, composition, null);
        var text = string.Join("\n", await CompositionKit.PageTextsAsync(pdf, report.PageCount));

        await Assert.That(text.IndexOf(SourceOne, StringComparison.Ordinal)).IsGreaterThan(text.IndexOf("Closing words.", StringComparison.Ordinal));
        await Assert.That(text.IndexOf("Source two.", StringComparison.Ordinal)).IsGreaterThan(text.IndexOf(SourceOne, StringComparison.Ordinal));
    }

    /// <summary>A formula read from MathML keeps its alternative text and reads as linear text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MathMLIsRead()
    {
        const string MathML = "<math alttext=\"x squared over two\"><mfrac><msup><mi>x</mi><mn>2</mn></msup><mn>2</mn></mfrac></math>";

        var formula = PdfMath.FromMathML(MathML);

        await Assert.That(formula.AlternativeText).IsEqualTo("x squared over two");
        await Assert.That(formula.Content).IsTypeOf<PdfMathFraction>();
    }

    /// <summary>MathML with a document type declaration is refused, so no entity can be expanded.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MathMLWithADoctypeIsRefused()
    {
        const string Hostile = "<!DOCTYPE math [<!ENTITY a \"aaaa\">]><math><mi>&a;</mi></math>";

        await Assert.That(static () => PdfMath.FromMathML(Hostile)).Throws<FormatException>();
    }

    /// <summary>A formula is drawn in the line of text it sits in.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FormulasAreDrawnInTheLine()
    {
        var formula = new PdfMath(new PdfMathFraction(PdfMathText.Identifier("a"), PdfMathText.Number("4")));

        var texts = Texts(PdfParagraph.Of(new PdfRun("Half of "), formula, new PdfRun(" is small")));

        await Assert.That(texts.Exists(static t => t.Text == "a")).IsTrue();
        await Assert.That(texts.Exists(static t => t.Text == "4")).IsTrue();
    }

    /// <summary>An inline graphic is drawn on the line of the text around it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task InlineGraphicsSitInTheLine()
    {
        var graphic = new PdfInlineGraphic(new Square(GraphicSide), GraphicSide, GraphicSide);
        var creator = CompositionKit.CreateCreator(false);
        var page = CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of(new PdfRun("Logo "), graphic, new PdfRun(" here")))).Pages[0];
        var fill = page.Commands.OfType<FillCommand>().Single();
        var logo = CompositionKit.TextOf(page).Find(static t => t.Text.StartsWith("Logo", StringComparison.Ordinal))!;

        await Assert.That(fill.Box.Y).IsLessThanOrEqualTo(logo.Y + 1F);
        await Assert.That(fill.Box.Y + fill.Box.Height).IsGreaterThan(logo.Y);
    }

    /// <summary>A custom block draws what its component draws, at the height it measured.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CustomBlocksDrawTheirComponent()
    {
        var creator = CompositionKit.CreateCreator(false);
        var block = new PdfCustomBlock(new Square(BlockHeight));
        var page = CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, block, PdfParagraph.Of("after"))).Pages[0];
        var fill = page.Commands.OfType<FillCommand>().Single();
        var after = CompositionKit.TextOf(page)[0];

        await Assert.That(fill.Box.Height).IsEqualTo(BlockHeight);
        await Assert.That(after.Y).IsLessThan(fill.Box.Y);
    }

    /// <summary>A component that throws is reported, and the rest of the document is still laid out.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FailingComponentsAreReported()
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, new PdfCustomBlock(new Failing()), PdfParagraph.Of("after"));

        var report = PdfComposer.Plan(creator, composition, null, CancellationToken.None);

        await Assert.That(report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.ComponentFailed)).IsTrue();
        await Assert.That(report.PageCount).IsEqualTo(1);
    }

    /// <summary>Lays a paragraph out.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The text of the first page.</returns>
    private static List<TextCommand> Texts(PdfParagraph paragraph)
    {
        var creator = CompositionKit.CreateCreator(false);
        return CompositionKit.TextOf(CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, paragraph)).Pages[0]);
    }

    /// <summary>A component that fills a square.</summary>
    /// <param name="side">The side of the square.</param>
    private sealed class Square(float side) : IPdfComponent
    {
        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => new(side, side);

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas) => canvas.FillRectangle(new(0F, 0F, side, side), PdfCanvasColor.Black);
    }

    /// <summary>A component that throws when it is measured.</summary>
    private sealed class Failing : IPdfComponent
    {
        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => throw new InvalidOperationException("broken");

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas) => throw new InvalidOperationException("broken");
    }
}
