// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks measuring, drawing, placing and splitting custom components.</summary>
public sealed class PdfCustomBlockTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 300F;

    /// <summary>The side of a small component.</summary>
    private const float Side = 40F;

    /// <summary>The height of one band of the tall component.</summary>
    private const float Band = 100F;

    /// <summary>The number of bands of the tall component.</summary>
    private const int BandCount = 4;

    /// <summary>The size of the text a component draws.</summary>
    private const float TextSize = 10F;

    /// <summary>The side of the test image in pixels.</summary>
    private const int Pixels = 4;

    /// <summary>The words a component draws.</summary>
    private const string Words = "drawn words";

    /// <summary>A small SVG picture.</summary>
    private const string Svg = """<svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"><rect width="10" height="10" fill="red"/></svg>""";

    /// <summary>The width of the column the test pages give.</summary>
    private const float Column = CompositionKit.PageWidth - (TwoBands * CompositionKit.Margin);

    /// <summary>Half a band.</summary>
    private const float HalfBand = Band / TwoBands;

    /// <summary>Two bands, or twice a length.</summary>
    private const int TwoBands = 2;

    /// <summary>Three bands, or three times a length.</summary>
    private const int ThreeBands = 3;

    /// <summary>The lines of the paragraph before the kept heading.</summary>
    private const int FillerLines = 8;

    /// <summary>Every drawing a component makes is placed, written and tagged with the component.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EveryDrawingIsPlacedAndWritten()
    {
        var creator = CompositionKit.CreateCreator(true);
        var font = PdfFontFamily.FromBundled(creator, PdfBundledFontFamily.Sans).Regular;
        var image = creator.AddRaster(new(PdfRasterFormat.Gray8, Pixels, Pixels, new byte[Pixels * Pixels]), PdfImageOptions.Default, CancellationToken.None);
        var drawn = new Drawings(font, image, PdfSvgImage.Parse(Svg));
        var block = new PdfCustomBlock(drawn) { AlternativeText = "A drawing", Id = "drawing", AssociatedFiles = [new("data.txt", "1"u8.ToArray())] };
        var composition = CompositionKit.Compose(creator, PageHeight, block);

        var page = CompositionKit.Layout(composition).Pages[0];
        var (pdf, report) = await CompositionKit.WriteAsync(creator, composition, null);
        using var document = PdfDocumentReader.Open(pdf, null);

        await Assert.That(drawn.Count).IsEqualTo(Drawings.Made);
        await Assert.That(drawn.Width).IsEqualTo(PdfComponentCanvas.MeasureText(font, TextSize, Words));
        await Assert.That(page.Commands.OfType<PathCommand>().Count()).IsEqualTo(Drawings.Paths);
        await Assert.That(page.Commands.OfType<StrokeCommand>().Count()).IsEqualTo(1);
        await Assert.That(page.Commands.OfType<TextCommand>().Count()).IsEqualTo(1);
        await Assert.That(page.Commands.OfType<ImageCommand>().Count()).IsEqualTo(1);
        await Assert.That(page.Commands.OfType<SvgCommand>().Count()).IsEqualTo(1);
        await Assert.That(page.Commands.OfType<AssociatedFileCommand>().Count()).IsEqualTo(1);
        await Assert.That(report.Diagnostics.Where(static d => d.Severity == PdfComposeSeverity.Error)).IsEmpty();
        await Assert.That(document.PageCount).IsEqualTo(1);
    }

    /// <summary>A component narrower than its column sits where its alignment puts it.</summary>
    /// <param name="alignment">The alignment.</param>
    /// <param name="left">Where the component's left edge is expected, from the column's left edge.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfTextAlignment.Left, 0F)]
    [Arguments(PdfTextAlignment.Center, (Column - Side) / TwoBands)]
    [Arguments(PdfTextAlignment.Right, Column - Side)]
    public async Task ComponentsAreAligned(PdfTextAlignment alignment, float left)
    {
        var block = new PdfCustomBlock(new Bands([], 1, Side)) { Alignment = alignment };

        var fill = Lay(block).Pages[0].Commands.OfType<FillCommand>().Single();

        await Assert.That(fill.Box.X).IsEqualTo(CompositionKit.Margin + left);
    }

    /// <summary>A tall component is split at its break points, and each drawing goes with the piece its middle is in.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TallComponentsAreSplitAtTheirBreakPoints()
    {
        float[] breaks = [float.NaN, -1F, 0F, Band, HalfBand, TwoBands * Band, ThreeBands * Band, BandCount * Band, BandCount * Band * TwoBands];
        var block = new PdfCustomBlock(new Bands(breaks, BandCount, Band));

        var pages = Lay(PdfParagraph.Of("before"), block).Pages;

        var fills = pages.Select(static p => p.Commands.OfType<FillCommand>().Count()).ToArray();
        await Assert.That(fills).IsEquivalentTo([TwoBands, TwoBands]);
        await Assert.That(pages[0].Commands.OfType<StrokeCommand>().Count()).IsEqualTo(0);
        await Assert.That(pages[^1].Commands.OfType<StrokeCommand>().Count()).IsEqualTo(1);
    }

    /// <summary>A component that does not fit below other content goes to the next page whole.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ComponentsThatDoNotFitMoveToTheNextPage()
    {
        var block = new PdfCustomBlock(new Bands([], 1, PageHeight - (ThreeBands * CompositionKit.Margin)));

        var pages = Lay(PdfParagraph.Of("before"), PdfParagraph.Of("more"), block).Pages;

        await Assert.That(pages.Count).IsEqualTo(TwoBands);
        await Assert.That(pages[1].Commands.OfType<FillCommand>().Count()).IsEqualTo(1);
    }

    /// <summary>A piece taller than a page is drawn on its own page and reported.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PiecesTallerThanAPageAreReported()
    {
        var block = new PdfCustomBlock(new Bands([], 1, PageHeight * TwoBands));

        var report = Plan(block);

        await Assert.That(report.Diagnostics.Any(static d => d.Issue == PdfComposeIssue.OversizedContent)).IsTrue();
        await Assert.That(report.PageCount).IsEqualTo(1);
    }

    /// <summary>A component wider than its column is drawn and reported.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task WideComponentsAreReported()
    {
        var report = Plan(new PdfCustomBlock(new Sized(CompositionKit.PageWidth, Side)));

        await Assert.That(report.Diagnostics.Single().Issue).IsEqualTo(PdfComposeIssue.OversizedContent);
    }

    /// <summary>A component that gives a size that is not one is dropped and reported.</summary>
    /// <param name="width">The width it gives.</param>
    /// <param name="height">The height it gives.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(float.NaN, Side)]
    [Arguments(Side, float.PositiveInfinity)]
    [Arguments(-1F, Side)]
    [Arguments(Side, -1F)]
    public async Task InvalidSizesAreReported(float width, float height)
    {
        var report = Plan(new PdfCustomBlock(new Sized(width, height)));

        await Assert.That(report.Diagnostics.Single().Issue).IsEqualTo(PdfComposeIssue.InvalidGeometry);
    }

    /// <summary>A component that throws while it draws is reported.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ComponentsThatFailToDrawAreReported()
    {
        var report = Plan(new PdfCustomBlock(new Sized(Side, Side) { Throws = true }));

        await Assert.That(report.Diagnostics.Single().Issue).IsEqualTo(PdfComposeIssue.ComponentFailed);
    }

    /// <summary>A heading kept with a component that does not fit below it moves to the next page with it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HeadingsStayWithTheComponentAfterThem()
    {
        var heading = PdfParagraph.Of("Heading") with { Format = new() { KeepWithNext = true } };
        var block = new PdfCustomBlock(new Bands([Band], TwoBands, Band));
        var filler = PdfParagraph.Of(string.Join("\n", Enumerable.Range(0, FillerLines).Select(static i => $"line {i}")));

        var pages = Lay(filler, heading, block).Pages;

        await Assert.That(CompositionKit.TextOf(pages[1])[0].Text).IsEqualTo("Heading");
    }

    /// <summary>A command goes with the piece its anchor is in, drawing outside the component with the first or last piece, and a command with no place with the first.</summary>
    /// <param name="anchor">The command's anchor, from the component's bottom.</param>
    /// <param name="first">Whether the piece is the first.</param>
    /// <param name="last">Whether the piece is the last.</param>
    /// <param name="expected">Whether the command goes with the piece.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(float.NaN, true, false, true)]
    [Arguments(float.NaN, false, true, false)]
    [Arguments(Band + Side, true, false, true)]
    [Arguments(Band + Side, false, false, false)]
    [Arguments(HalfBand, false, false, true)]
    [Arguments(-Side, false, false, false)]
    [Arguments(-Side, false, true, true)]
    public async Task CommandsGoWithTheirPiece(float anchor, bool first, bool last, bool expected) =>
        await Assert.That(CustomBlockFlow.IsInPiece(anchor, Band, 0F, first, last)).IsEqualTo(expected);

    /// <summary>The next break after the last one is the component's height.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BreaksPastTheLastAreTheHeight()
    {
        var drawing = new CustomBlockFlow.ComponentDrawing(Side, Band, [], [HalfBand, Band]);

        await Assert.That(drawing.NextBreak(0F)).IsEqualTo(HalfBand);
        await Assert.That(drawing.NextBreak(Band)).IsEqualTo(Band);
    }

    /// <summary>Lays blocks out on the test pages.</summary>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The layout.</returns>
    private static DocumentLayout Lay(params PdfBlock[] blocks) => CompositionKit.Layout(CompositionKit.Compose(CompositionKit.CreateCreator(false), PageHeight, blocks));

    /// <summary>Plans blocks on the test pages.</summary>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The report.</returns>
    private static PdfComposeReport Plan(params PdfBlock[] blocks)
    {
        var creator = CompositionKit.CreateCreator(false);
        return PdfComposer.Plan(creator, CompositionKit.Compose(creator, PageHeight, blocks), null, CancellationToken.None);
    }

    /// <summary>A component that draws one of everything a canvas draws.</summary>
    /// <param name="font">The font of its text.</param>
    /// <param name="image">Its image.</param>
    /// <param name="svg">Its SVG picture.</param>
    private sealed class Drawings(PdfCanvasFont font, PdfCreatedImage image, PdfSvgImage svg) : IPdfComponent
    {
        /// <summary>The number of drawings it makes, leaving out empty text.</summary>
        internal const int Made = 9;

        /// <summary>The number of paths it draws.</summary>
        internal const int Paths = 5;

        /// <summary>Half the side of a small component.</summary>
        private const float HalfSide = Side / TwoBands;

        /// <summary>A quarter of the side of a small component.</summary>
        private const float QuarterSide = HalfSide / TwoBands;

        /// <summary>The grey of the filled ellipse.</summary>
        private const float MidGray = 0.5F;

        /// <summary>Gets the number of drawings the canvas held.</summary>
        internal int Count { get; private set; }

        /// <summary>Gets the measured width of its words.</summary>
        internal float Width { get; private set; }

        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => new(Side, Side);

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas)
        {
            var pen = new PdfPen(PdfCanvasColor.Black, 1F);
            Width = PdfComponentCanvas.MeasureText(font, TextSize, Words);
            canvas.StrokeLine(pen, 0F, 0F, Side, Side);
            canvas.DrawPath(new PdfComponentPath().Ellipse(HalfSide, HalfSide, QuarterSide, QuarterSide), PdfCanvasColor.Gray(MidGray), pen);
            canvas.DrawPath(new PdfComponentPath().Rectangle(0F, 0F, QuarterSide, QuarterSide), PdfCanvasColor.Black, null);
            canvas.DrawPath(new PdfComponentPath().MoveTo(0F, Side).LineTo(Side, Side), null, pen);
            canvas.DrawPath(new(), PdfCanvasColor.Black, pen);
            canvas.DrawPath(new PdfComponentPath().MoveTo(0F, 0F).LineTo(1F, 1F), null, null);
            canvas.DrawText(font, TextSize, PdfCanvasColor.Black, 0F, TextSize, Words);
            canvas.DrawText(font, TextSize, PdfCanvasColor.Black, 0F, TextSize, string.Empty);
            canvas.DrawImage(image, new(0F, 0F, HalfSide, HalfSide));
            canvas.DrawSvg(svg, new(HalfSide, 0F, HalfSide, HalfSide));
            Count = canvas.Count;
        }
    }

    /// <summary>A component of filled bands, one above the other, with a line across the whole of it.</summary>
    /// <param name="breaks">The break points it gives.</param>
    /// <param name="count">The number of bands.</param>
    /// <param name="height">The height of a band.</param>
    private sealed class Bands(float[] breaks, int count, float height) : IPdfComponent
    {
        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => new(Side, count * height) { BreakPoints = breaks };

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas)
        {
            for (var i = 0; i < count; i++)
            {
                canvas.FillRectangle(new(0F, i * height, Side, height - 1F), PdfCanvasColor.Black);
            }

            if (count > 1)
            {
                canvas.StrokeLine(new(PdfCanvasColor.Black, 1F), 0F, 0F, 0F, count * height);
            }
        }
    }

    /// <summary>A component of a given size that fills itself, or throws while it draws.</summary>
    /// <param name="width">The width it gives.</param>
    /// <param name="height">The height it gives.</param>
    private sealed class Sized(float width, float height) : IPdfComponent
    {
        /// <summary>Gets a value indicating whether it throws while it draws.</summary>
        internal bool Throws { get; init; }

        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => new(width, height);

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas)
        {
            if (Throws)
            {
                throw new InvalidOperationException("broken");
            }

            canvas.FillRectangle(new(0F, 0F, width, height), PdfCanvasColor.Black);
        }
    }
}
