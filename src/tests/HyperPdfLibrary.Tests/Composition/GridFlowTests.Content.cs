// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Barcodes;
using HyperPdfLibrary.Charts;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks splitting cells that hold pictures, codes, charts, links, fields and drawings.</summary>
public sealed partial class GridFlowTests
{
    /// <summary>The side of the pictures in the split cell.</summary>
    private const float PictureSide = 40F;

    /// <summary>The grey of the shaded cell.</summary>
    private const float PaleGray = 0.9F;

    /// <summary>The name of the layer inside the cell.</summary>
    private const string CellLayer = "cells";

    /// <summary>The text of the cell of a group's second row.</summary>
    private const string LowerRight = "lower right";

    /// <summary>The number of lines that leave less than a line of room at the foot of the first page.</summary>
    private const int FillLines = 9;

    /// <summary>The side of the test image in pixels.</summary>
    private const int ImagePixels = 4;

    /// <summary>A small SVG picture.</summary>
    private const string Picture = """<svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"><rect width="10" height="10" fill="red"/></svg>""";

    /// <summary>The categories of the test chart.</summary>
    private static readonly string[] ChartNames = ["A", "B"];

    /// <summary>The values of the test chart.</summary>
    private static readonly double[] ChartAmounts = [1D, Two];

    /// <summary>A shaded cell of every kind of content is split across pages, and every drawing is placed once.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CellsOfEveryKindOfContentAreSplit()
    {
        var creator = CompositionKit.CreateCreator(false);
        var image = creator.AddRaster(new(PdfRasterFormat.Gray8, ImagePixels, ImagePixels, new byte[ImagePixels * ImagePixels]), PdfImageOptions.Default, CancellationToken.None);
        var chart = new PdfChart(PdfChartKind.Column, "Chart", ChartNames, new PdfChartSeries[] { new("S", ChartAmounts) });
        PdfBlock[] blocks =
        [
            PdfParagraph.Of(Lines(Amount)),
            new PdfImageBlock(image) { Width = PictureSide, Height = PictureSide },
            new PdfBarcodeBlock(PdfBarcode.CreateQr("code", PdfQrErrorCorrection.Low), PictureSide, PictureSide),
            new PdfChartBlock(chart, PictureSide),
            PdfSvgImage.Parse(Picture).ToBlock(),
            PdfParagraph.Of(new PdfBookmark("mark"), new PdfRun("See "), PdfHyperlink.To(PdfLinkTarget.ToUri("https://example.com/"), "the site"), new PdfFormField(PdfFieldType.Text, "name")),
            PdfParagraph.Of(new PdfInlineImage(image, PictureSide, PictureSide)),
            new PdfCustomBlock(new Drawing()),
            PdfParagraph.Of(Lines(Amount)),
        ];
        var grid = new PdfGrid([PdfGridColumn.Star(1F)], [new([new PdfGridCell(blocks) { Shading = PdfCanvasColor.Gray(PaleGray) }])]);

        var pages = CompositionKit.Layout(Compose(grid)).Pages;
        var commands = pages.SelectMany(static p => p.Commands).ToList();

        await Assert.That(pages.Count).IsGreaterThan(1);
        await Assert.That(commands.OfType<ImageCommand>().Count()).IsEqualTo(Two);
        await Assert.That(commands.OfType<BarcodeCommand>().Count()).IsEqualTo(1);
        await Assert.That(commands.OfType<ChartCommand>().Count()).IsEqualTo(1);
        await Assert.That(commands.OfType<SvgCommand>().Count()).IsEqualTo(1);
        await Assert.That(commands.OfType<LinkCommand>().Count()).IsEqualTo(1);
        await Assert.That(commands.OfType<FormWidgetCommand>().Count()).IsEqualTo(1);
        await Assert.That(commands.OfType<PathCommand>().Count()).IsEqualTo(1);
        await Assert.That(pages.TrueForAll(static p => p.Commands.OfType<FillCommand>().Any())).IsTrue();
    }

    /// <summary>A split cell keeps a layered paragraph with files, whose layer and file markers take no room, on its first part.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LayeredContentInSplitCellsIsKept()
    {
        var data = new HyperPdfLibrary.Document.PdfAttachmentSpec("cell.txt", "1"u8.ToArray());
        var layered = PdfParagraph.Of("layered") with { Layer = CellLayer, AssociatedFiles = [data] };
        var grid = new PdfGrid([PdfGridColumn.Star(1F)], [new([new PdfGridCell([layered, PdfParagraph.Of(Lines(TallLines))])])]);

        var pages = CompositionKit.Layout(Compose(grid) with { Layers = [new(CellLayer)] }).Pages;

        await Assert.That(pages[0].Commands.OfType<LayerCommand>().Count()).IsEqualTo(Two);
        await Assert.That(pages[0].Commands.OfType<AssociatedFileCommand>().Count()).IsEqualTo(1);
    }

    /// <summary>
    /// A group of rows joined by a tall spanning cell starts on the next page when no line of it fits at the foot of a page, and a
    /// cell of its second row is drawn only once the split reaches it.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SpanningGroupsWaitForRoom()
    {
        var spanning = new PdfGridCell([PdfParagraph.Of(Lines(TallLines))]) { RowSpan = Two };
        var rows = new PdfGridRow[] { new([spanning, PdfGridCell.Of("top right")]), PdfGridRow.Of(LowerRight) };
        var grid = new PdfGrid([PdfGridColumn.Star(1F), PdfGridColumn.Star(1F)], rows);

        var pages = CompositionKit.Layout(Compose(PdfParagraph.Of(Lines(FillLines)), grid)).Pages;
        var seen = AllText(pages);

        await Assert.That(CompositionKit.TextOf(pages[0]).Exists(static t => t.Text == Line(0) && t.X > CompositionKit.Margin)).IsFalse();
        await Assert.That(seen.Count(static t => t == LowerRight)).IsEqualTo(1);
        await Assert.That(seen.Count(static t => t == "top right")).IsEqualTo(1);
    }

    /// <summary>
    /// A cell of a group's second row that starts below the first part is left out of it and drawn once in a later part, and
    /// does not stretch the first part, or its borders, past the foot of the page.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LowerCellsWaitForTheirPart()
    {
        var spanning = new PdfGridCell([PdfParagraph.Of("left")]) { RowSpan = Two };
        var rows = new PdfGridRow[] { new([spanning, PdfGridCell.Of(Lines(TallLines))]), PdfGridRow.Of(LowerRight) };
        var grid = new PdfGrid([PdfGridColumn.Star(1F), PdfGridColumn.Star(1F)], rows) { Lines = PdfBorderSide.Solid(1F, PdfCanvasColor.Black) };

        var pages = CompositionKit.Layout(Compose(grid)).Pages;

        await Assert.That(CompositionKit.TextOf(pages[0]).Exists(static t => t.Text == LowerRight)).IsFalse();
        await Assert.That(AllText(pages).Count(static t => t == LowerRight)).IsEqualTo(1);
        await Assert.That(AllText(pages).Count(static t => t.StartsWith("line ", StringComparison.Ordinal))).IsEqualTo(TallLines);
        await Assert.That(pages.TrueForAll(static p => p.Commands.TrueForAll(static c => float.IsNaN(c.Low) || c.Low >= CompositionKit.Margin - Slack))).IsTrue();
    }

    /// <summary>A marker with no place on the page, such as a layer's start, counts as at the top of its cell.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MarkersWithoutAPlaceAreAtTheTop() =>
        await Assert.That(GridGroupSplit.Top(new LayerCommand(CellLayer, true))).IsEqualTo(0F);

    /// <summary>A drawing of a line and a path.</summary>
    private sealed class Drawing : IPdfComponent
    {
        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => new(PictureSide, PictureSide);

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas)
        {
            var pen = new PdfPen(PdfCanvasColor.Black, 1F);
            canvas.StrokeLine(pen, 0F, 0F, PictureSide, PictureSide);
            canvas.DrawPath(new PdfComponentPath().MoveTo(0F, PictureSide).CurveTo(1F, 1F, Two, Two, PictureSide, 0F), null, pen);
        }
    }
}
