// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Barcodes;
using HyperPdfLibrary.Charts;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Gives every number a caller can set on a layout, one at a time, a value such as not a number, infinity, zero or a
/// negative. Each document is refused or finishes within a bounded number of pages.
/// </summary>
public sealed class LayoutInputFuzzTests
{
    /// <summary>The most pages a document with one odd number in it may come to.</summary>
    private const int PageLimit = 20_000;

    /// <summary>The seconds one document may take before it is taken to be stuck; a build machine under load is slow, not stuck.</summary>
    private const int Seconds = 300;

    /// <summary>The number of documents of words.</summary>
    private const int Samples = 1;

    /// <summary>The longest word.</summary>
    private const int LongestWord = 8;

    /// <summary>The paragraphs of the long text, enough for more than one page.</summary>
    private const int Repeats = 40;

    /// <summary>The side of the picture in pixels.</summary>
    private const int Pixels = 4;

    /// <summary>The height of a chart.</summary>
    private const float Tall = 60F;

    /// <summary>The height of a page.</summary>
    private const float PageHigh = 300F;

    /// <summary>The bytes of a pixel.</summary>
    private const int Channels = 3;

    /// <summary>The smallest generated huge value.</summary>
    private const float SmallestHuge = 1e7F;

    /// <summary>The largest generated huge value.</summary>
    private const float LargestHuge = 1e9F;

    /// <summary>The generated negative value nearest zero.</summary>
    private const float SmallestNegative = 1e-3F;

    /// <summary>The words the documents are filled with.</summary>
    private static readonly Gen<string> Words = Gen.Char['a', 'z'].Array[1, LongestWord].Select(static letters => new string(letters));

    /// <summary>The values always tried for each number, beside a generated huge and a generated negative one.</summary>
    private static readonly float[] Hostile = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, 0F, -1F, float.MaxValue, 1e30F, 1e-30F];

    /// <summary>The documents, each asking for its numbers by name.</summary>
    private static readonly Func<Numbers, string, CancellationToken, Task<int>>[] Documents = [ComposeAsync, ExtrasAsync, FlowAsync, DrawAsync, ExportAsync];

    /// <summary>Whatever one number is, the document is refused or comes to a bounded number of pages.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task AnyOneNumberIsRefusedOrBounded(CancellationToken cancellationToken) =>
        Gen.Select(Words, Gen.Float[SmallestHuge, LargestHuge], Gen.Float[-LargestHuge, -SmallestNegative]).SampleAsync(
            async (word, huge, negative) =>
            {
                float[] values = [.. Hostile, huge, negative];
                var failures = new List<string>();
                for (var i = 0; i < Documents.Length; i++)
                {
                    var plain = new Numbers(null, 0F);
                    _ = await Documents[i](plain, word, cancellationToken);
                    foreach (var name in plain.Names.Distinct(StringComparer.Ordinal))
                    {
                        foreach (var value in values)
                        {
                            await TryAsync(Documents[i], new(name, value), word, failures, cancellationToken);
                        }
                    }
                }

                await Assert.That(string.Join("; ", failures)).IsEqualTo(string.Empty);
            },
            iter: Samples,
            threads: 1);

    /// <summary>Makes one document with one odd number, and notes a failure that is not a refusal.</summary>
    /// <param name="document">The document.</param>
    /// <param name="numbers">Its numbers.</param>
    /// <param name="word">Its words.</param>
    /// <param name="failures">Where failures go.</param>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The task.</returns>
    private static async Task TryAsync(Func<Numbers, string, CancellationToken, Task<int>> document, Numbers numbers, string word, List<string> failures, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(Seconds));
        try
        {
            var pages = await document(numbers, word, limit.Token);
            if (pages > PageLimit)
            {
                failures.Add($"{numbers.Target}={numbers.Value}: {pages} pages");
            }
        }
        catch (Exception error) when (error is not (ArgumentException or InvalidOperationException or PdfException or FormatException))
        {
            failures.Add($"{numbers.Target}={numbers.Value}: {error.GetType().Name}");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or PdfException or FormatException)
        {
            // A refusal is allowed.
        }
    }

    /// <summary>Makes a composition using every block with a number.</summary>
    /// <param name="n">The numbers.</param>
    /// <param name="word">Its words.</param>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The number of pages.</returns>
    private static async Task<int> ComposeAsync(Numbers n, string word, CancellationToken cancellationToken)
    {
        var creator = CompositionKit.CreateCreator(true);
        var styles = PdfStyleSheet.CreateDefault(PdfFontFamily.FromBundled(creator, PdfBundledFontFamily.Sans), n.F("style.size"));
        var image = creator.AddRaster(new(PdfRasterFormat.Rgb24, Pixels, Pixels, new byte[Pixels * Pixels * Channels]), PdfImageOptions.Default, cancellationToken);
        var side = new PdfBorderSide(n.F("border.width"), PdfCanvasColor.Black, PdfLineStyle.Solid);
        var paragraph = LongParagraph(n, word);
        var blocks = Blocks(n, word, image, paragraph, side);
        var setup = Setup(n);
        var section = new PdfSection(blocks)
        {
            Setup = setup,
            Header = PdfRunningContent.Of(PdfParagraph.Of(word)),
            Footer = PdfRunningContent.Of(PdfParagraph.Of(word)),
            Columns = new(n.I("columns.count")) { Gap = n.F("columns.gap"), Widths = [n.F("columns.width"), 1F] },
        };
        var composition = new PdfComposition(styles, [section]) { Title = "Fuzz", Author = "Fuzz" };
        var options = new PdfComposeOptions { MaximumPasses = n.I("compose.passes") };
        var report = await PdfComposer.ComposeAsync(creator, composition, options, cancellationToken);
        using var document = PdfDocumentReader.Open(creator.ToArray(), null);
        _ = PdfComposer.AddFormFields(document, report, cancellationToken);
        return report.PageCount;
    }

    /// <summary>Lays out drawings, hyphenated text, a link, document parts, a drawing read from markup and Markdown.</summary>
    /// <param name="n">The numbers.</param>
    /// <param name="word">Its words.</param>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The number of pages.</returns>
    private static async Task<int> ExtrasAsync(Numbers n, string word, CancellationToken cancellationToken)
    {
        var creator = CompositionKit.CreateCreator(true);
        var font = creator.EmbedBundledFont(PdfBundledFontFamily.Sans, false, false);
        var styles = CompositionKit.CreateStyles(creator);
        var svg = new PdfSvgOptions { MaximumLength = n.I("svg.length"), MaximumElements = n.I("svg.elements"), MaximumDepth = n.I("svg.depth"), MaximumPathCommands = n.I("svg.commands") };
        var markdown = PdfMarkdown.Convert($"> - {word}[^a]\n>   - {word}\n\n[^a]: {word}\n", new() { MaximumNesting = n.I("markdown.nesting") }, cancellationToken);
        var hyphenated = new PdfParagraph([new PdfRun(string.Join(' ', Enumerable.Repeat(word + word + word, Repeats)))])
        {
            Format = new()
            {
                OutlineLevel = n.I("paragraph.outline"),
                Alignment = PdfTextAlignment.Justify,
                Hyphenate = true,
                HyphenationMinimumWord = n.I("hyphen.word"),
                HyphenationMinimumBefore = n.I("hyphen.before"),
                HyphenationMinimumAfter = n.I("hyphen.after"),
            },
        };
        PdfBlock[] blocks =
        [
            hyphenated,
            new PdfParagraph([new PdfHyperlink(PdfLinkTarget.ToPage(n.I("link.page")), [new PdfRun(word)])]),
            new PdfCustomBlock(Drawing(n, word, font)),
            new PdfCustomBlock(PdfSvgImage.Parse("<svg viewBox=\"0 0 10 10\"><g><path d=\"M0 0 L5 5\" stroke=\"red\"/></g></svg>", svg)),
            new PdfChartBlock(Chart(n, word, PdfChartKind.Column), Tall),
            new PdfChartBlock(Chart(n, word, PdfChartKind.Pie), Tall),
            new PdfChartBlock(Chart(n, word, PdfChartKind.Line), Tall) { SpaceBefore = n.F("chart.before"), SpaceAfter = n.F("chart.after") },
            new PdfBarcodeBlock(PdfBarcode.CreateCode39("A1"), Tall, Tall) { SpaceBefore = n.F("barcode.before"), SpaceAfter = n.F("barcode.after") },
            .. markdown.Blocks,
        ];
        var section = new PdfSection(blocks) { Setup = CompositionKit.CreateSetup(PageHigh), DocumentPart = new([word, word]) };
        var composition = new PdfComposition(styles, [section]) { Title = "Fuzz", DocumentPartRecordLevel = n.I("part.level") };
        var report = await PdfComposer.ComposeAsync(creator, composition, new() { Hyphenator = new Halves() }, cancellationToken);
        return creator.ToArray().Length > 0 ? report.PageCount : 0;
    }

    /// <summary>Makes a chart with one number of the caller's.</summary>
    /// <param name="n">The numbers.</param>
    /// <param name="word">Its words.</param>
    /// <param name="kind">The kind of chart.</param>
    /// <returns>The chart.</returns>
    private static PdfChart Chart(Numbers n, string word, PdfChartKind kind) =>
        new(kind, word, new[] { word, word }, new PdfChartSeries[] { new("s", new double[] { n.F("chart.value"), word.Length }) });

    /// <summary>Makes a drawing whose lines, paths and text are placed by the caller's numbers.</summary>
    /// <param name="n">The numbers.</param>
    /// <param name="word">Its words.</param>
    /// <param name="font">A font.</param>
    /// <returns>The drawing.</returns>
    private static Drawn Drawing(Numbers n, string word, PdfCanvasFont font)
    {
        var width = n.F("pen.width");
        var dash = n.F("pen.dash");
        var line = n.F("line.x");
        var size = n.F("drawn.size");
        var x = n.F("drawn.x");
        var curve = n.F("path.x");
        var radius = n.F("path.radius");
        var measured = n.F("measure.size");
        return new(canvas =>
        {
            var pen = new PdfPen(PdfCanvasColor.Black, width) { Dash = new[] { dash, dash } };
            var path = new PdfComponentPath().MoveTo(curve, curve).LineTo(1F, curve).CurveTo(curve, 1F, curve, curve, 1F, curve);
            _ = path.Rectangle(curve, curve, curve, curve).Ellipse(curve, curve, radius, radius);
            canvas.DrawPath(path, PdfCanvasColor.Black, pen);
            canvas.StrokeLine(pen, line, line, 1F, 1F);
            canvas.DrawText(font, size, PdfCanvasColor.Black, x, x, word);
            _ = PdfComponentCanvas.MeasureText(font, measured, word);
        });
    }

    /// <summary>Makes a long paragraph with a tab stop.</summary>
    /// <param name="n">The numbers.</param>
    /// <param name="word">Its words.</param>
    /// <returns>The paragraph.</returns>
    private static PdfParagraph LongParagraph(Numbers n, string word)
    {
        var text = string.Join(' ', Enumerable.Repeat(word, Repeats));
        var paragraph = new PdfParagraph([new PdfRun(text) { Format = new() { Size = n.F("run.size") } }, PdfTab.Instance, new PdfRun(word)])
        {
            Format = new()
            {
                LeftIndent = n.F("paragraph.left"),
                RightIndent = n.F("paragraph.right"),
                FirstLineIndent = n.F("paragraph.first"),
                SpaceBefore = n.F("paragraph.before"),
                SpaceAfter = n.F("paragraph.after"),
                LineSpacing = n.F("paragraph.leading"),
                TabStops = [new(n.F("tab.position"), PdfTabAlignment.Left, PdfTabLeader.Dots)],
            },
        };

        return paragraph;
    }

    /// <summary>Makes one of every kind of block that has a number.</summary>
    /// <param name="n">The numbers.</param>
    /// <param name="word">Their words.</param>
    /// <param name="image">A picture.</param>
    /// <param name="paragraph">A long paragraph.</param>
    /// <param name="side">A border.</param>
    /// <returns>The blocks.</returns>
    private static PdfBlock[] Blocks(Numbers n, string word, PdfCreatedImage image, PdfParagraph paragraph, PdfBorderSide side)
    {
        var frame = new PdfFrame([PdfParagraph.Of(word)])
        {
            Width = n.F("frame.width"),
            Height = n.F("frame.height"),
            Left = n.F("frame.left"),
            Top = n.F("frame.top"),
            Padding = new(n.F("frame.padding.left"), n.F("frame.padding.top"), n.F("frame.padding.right"), n.F("frame.padding.bottom")),
            Borders = PdfBorders.Box(side),
            SpaceBefore = n.F("frame.before"),
            SpaceAfter = n.F("frame.after"),
        };
        return
        [
            paragraph,
            new PdfRule { Thickness = n.F("rule.thickness"), SpaceBefore = n.F("rule.before"), SpaceAfter = n.F("rule.after") },
            frame,
            frame with { Position = PdfFramePosition.Margin, Wrap = PdfFrameWrap.Left },
            frame with { Position = PdfFramePosition.Page, Wrap = PdfFrameWrap.None },
            Grid(n, word, paragraph, side),
            new PdfImageBlock(image) { Width = n.F("image.width"), Height = n.F("image.height"), SpaceBefore = n.F("image.before"), SpaceAfter = n.F("image.after") },
            new PdfChartBlock(new(PdfChartKind.Column, word, new[] { word }, new PdfChartSeries[] { new("s", new double[] { word.Length }) }), n.F("chart.height")) { Width = n.F("chart.width") },
            new PdfBarcodeBlock(PdfBarcode.CreateCode39("A1"), n.F("barcode.width"), n.F("barcode.height")),
            new PdfCustomBlock(new Sized(n.F("component.width"), n.F("component.height"), n.F("component.break"))) { SpaceBefore = n.F("component.before"), SpaceAfter = n.F("component.after") },
            new PdfParagraph(
            [
                new PdfInlineImage(image, n.F("inline.width"), n.F("inline.height")) { BaselineOffset = n.F("inline.offset") },
                new PdfInlineGraphic(new Sized(Pixels, Pixels, Pixels), n.F("graphic.width"), n.F("graphic.height")) { BaselineOffset = n.F("graphic.offset") },
                new PdfFormField(PdfFieldType.Text, "field") { Width = n.F("field.width"), Height = n.F("field.height"), MaxLength = n.I("field.length"), FontSize = n.F("field.size") },
                new PdfFootnote([PdfParagraph.Of(word)]),
            ]),
            new PdfList(PdfListKind.Numbered, [new([PdfParagraph.Of(word)])]) { Start = n.I("list.start"), Indent = n.F("list.indent") },
            new PdfTableOfContents { MinimumLevel = n.I("contents.minimum"), MaximumLevel = n.I("contents.maximum"), LevelIndent = n.F("contents.indent") },
            PdfParagraph.Heading(n.I("heading.level"), word),
        ];
    }

    /// <summary>Makes the page setup.</summary>
    /// <param name="n">The numbers.</param>
    /// <returns>The setup.</returns>
    private static PdfPageSetup Setup(Numbers n) => new()
    {
        Size = new(n.F("page.width"), n.F("page.height")),
        MarginTop = n.F("margin.top"),
        MarginBottom = n.F("margin.bottom"),
        MarginLeft = n.F("margin.left"),
        MarginRight = n.F("margin.right"),
        Gutter = n.F("margin.gutter"),
        HeaderDistance = n.F("header.distance"),
        FooterDistance = n.F("footer.distance"),
        StartPageNumber = n.I("page.number"),
    };

    /// <summary>Makes a grid with sized columns and rows, spans, and heading and footing rows.</summary>
    /// <param name="n">The numbers.</param>
    /// <param name="word">Its words.</param>
    /// <param name="paragraph">A long paragraph.</param>
    /// <param name="side">A border.</param>
    /// <returns>The grid.</returns>
    private static PdfGrid Grid(Numbers n, string word, PdfParagraph paragraph, PdfBorderSide side)
    {
        var cell = new PdfGridCell([PdfParagraph.Of(word)]);
        var spanning = new PdfGridCell([paragraph]) { ColumnSpan = n.I("cell.columns"), RowSpan = n.I("cell.rows") };
        return new(
            [PdfGridColumn.Fixed(n.F("column.fixed")), PdfGridColumn.Star(n.F("column.star"))],
            [new([cell, cell]), new([spanning, cell]) { MinHeight = n.F("row.height") }, new([cell]), new([cell, cell])])
        {
            HeaderRows = n.I("grid.headers"),
            FooterRows = n.I("grid.footers"),
            Width = n.F("grid.width"),
            SpaceBefore = n.F("grid.before"),
            SpaceAfter = n.F("grid.after"),
            Lines = side,
            CellPadding = new(n.F("cell.padding.left"), n.F("cell.padding.top"), n.F("cell.padding.right"), n.F("cell.padding.bottom")),
        };
    }

    /// <summary>Makes a flow using every block with a number, a page template and a watermark.</summary>
    /// <param name="n">The numbers.</param>
    /// <param name="word">Its words.</param>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The number of pages.</returns>
    private static Task<int> FlowAsync(Numbers n, string word, CancellationToken cancellationToken)
    {
        var creator = CompositionKit.CreateCreator(true);
        var font = creator.EmbedBundledFont(PdfBundledFontFamily.Sans, false, false);
        var image = creator.AddRaster(new(PdfRasterFormat.Rgb24, Pixels, Pixels, new byte[Pixels * Pixels * Channels]), PdfImageOptions.Default, cancellationToken);
        var text = string.Join(' ', Enumerable.Repeat(word, Repeats));
        var template = Template(n, word, image);
        var options = new PdfFlowOptions(font)
        {
            PageWidth = n.F("flow.width"),
            PageHeight = n.F("flow.height"),
            Margin = n.F("flow.margin"),
            BodySize = n.F("flow.size"),
            LineSpacing = n.F("flow.leading"),
            PageNumberOffset = n.F("flow.number"),
            PageNumbers = true,
            PageTemplate = template,
        };
        PdfFlowBlock[] blocks =
        [
            new PdfFlowHeading(n.I("flow.level"), word) { Badge = new(word, default) { FontSize = n.F("badge.size") } },
            new PdfFlowParagraph(text),
            new PdfFlowBookmark(n.I("bookmark.level"), word),
            new PdfFlowCodeBlock($"{word}\n\t{text}")
            {
                FontSize = n.F("code.size"),
                LineSpacing = n.F("code.leading"),
                Padding = n.F("code.padding"),
                Indent = n.F("code.indent"),
                TabSpaces = n.I("code.tabs"),
            },
            new PdfFlowImage(image, word, n.F("flowimage.width")),
            new PdfFlowRule { Thickness = n.F("flowrule.thickness"), Width = n.F("flowrule.width"), SpaceBefore = n.F("flowrule.before"), SpaceAfter = n.F("flowrule.after") },
            SimpleTable(n, word),
            RichTable(n, word),
        ];
        return Task.FromResult(PdfTextFlow.Add(creator, blocks, options, cancellationToken));
    }

    /// <summary>Makes a page template with bands, a background and a watermark.</summary>
    /// <param name="n">The numbers.</param>
    /// <param name="word">Its words.</param>
    /// <param name="image">A picture.</param>
    /// <returns>The template.</returns>
    private static PdfPageTemplate Template(Numbers n, string word, PdfCreatedImage image)
    {
        var band = new PdfPageBand([new PdfPageBandText(word) { FontSize = n.F("band.text") }, new PdfPageBandImage(image) { Height = n.F("band.image") }])
        {
            Height = n.F("band.height"),
            Spacing = n.F("band.spacing"),
            Inset = n.F("band.inset"),
            Rule = new(0F, 0F, 0F, n.F("band.rule")),
        };
        var watermark = PdfWatermark.FromText(word) with
        {
            FontSize = n.F("watermark.size"),
            Opacity = n.F("watermark.opacity"),
            Angle = n.F("watermark.angle"),
            CenterX = n.F("watermark.x"),
            CenterY = n.F("watermark.y"),
        };
        var background = new PdfPageBackground
        {
            Bands = [new(PdfPageEdge.Top, n.F("background.band"), default)],
            Rectangles = [new(n.F("background.x"), n.F("background.y"), n.F("background.width"), n.F("background.height"), default)],
        };
        return new() { Header = band, Footer = band, Watermark = watermark, Background = background, FirstPageNumber = n.I("template.number") };
    }

    /// <summary>Makes a table of plain cells.</summary>
    /// <param name="n">The numbers.</param>
    /// <param name="word">Its words.</param>
    /// <returns>The table.</returns>
    private static PdfFlowTable SimpleTable(Numbers n, string word)
    {
        var row = new PdfTableRow([new(word), new(word)]);
        var table = new PdfFlowTable([row, row, row])
        {
            HeaderRows = n.I("table.headers"),
            CellPadding = n.F("table.padding"),
            FontSize = n.F("table.size"),
            ColumnWidths = [n.F("table.width")],
            ColumnSizing = [PdfTableColumnWidth.Auto, PdfTableColumnWidth.Fixed(n.F("table.sizing"))],
        };
        return table.WithStyle(new() { CellPadding = n.F("table.style.padding") }, CancellationToken.None);
    }

    /// <summary>Makes a table with spans, sized rows and styled cells.</summary>
    /// <param name="n">The numbers.</param>
    /// <param name="word">Its words.</param>
    /// <returns>The table.</returns>
    private static PdfFlowTable RichTable(Numbers n, string word)
    {
        var text = string.Join(' ', Enumerable.Repeat(word, Repeats));
        var styled = new PdfTableCell(text) { FontSize = n.F("cell.size"), RowSpan = n.I("tablecell.rows"), ColumnSpan = n.I("tablecell.columns") };
        var runs = PdfTableCell.FromRuns(new PdfTextRun(word) { FontSize = n.F("textrun.size") });
        return new([new([styled, runs]) { Height = n.F("tablerow.height") }, new([new(word)]), new([new(word), new(word)])])
        {
            HeaderRows = 0,
            CellPadding = n.F("rich.padding"),
            FontSize = n.F("rich.size"),
            ColumnSizing = [PdfTableColumnWidth.Proportional(n.F("rich.proportional")), PdfTableColumnWidth.Relative(n.F("rich.relative"))],
        };
    }

    /// <summary>Draws boxes of text on a page and wraps lines.</summary>
    /// <param name="n">The numbers.</param>
    /// <param name="word">Its words.</param>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>The number of pages.</returns>
    private static Task<int> DrawAsync(Numbers n, string word, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var creator = CompositionKit.CreateCreator(false);
        var font = creator.EmbedBundledFont(PdfBundledFontFamily.Sans, false, false);
        var text = string.Join(' ', Enumerable.Repeat(word, Repeats));
        var style = new PdfTextStyle(font, n.F("text.size"), PdfCanvasColor.Black) { Format = new() { LineSpacing = n.F("text.leading") } };
        var box = new PdfCanvasBox(n.F("box.x"), n.F("box.y"), n.F("box.width"), n.F("box.height"));
        var page = creator.BeginPage(n.F("canvas.width"), n.F("canvas.height"));
        _ = page.DrawTextBox(style, box, text);
        page.DrawAlignedText(style, box, word);
        page.DrawText(font, n.F("canvas.size"), n.F("canvas.x"), n.F("canvas.y"), word);
        var lines = new List<PdfTextLine>();
        PdfTextWrapper.Wrap(font, n.F("wrap.size"), text, n.F("wrap.width"), lines);
        _ = page.Finish();
        return Task.FromResult(creator.ToArray().Length > 0 ? 1 : 0);
    }

    /// <summary>Exports a small composed document in chunks and tables.</summary>
    /// <param name="n">The numbers.</param>
    /// <param name="word">Its words.</param>
    /// <param name="cancellationToken">Cancels export.</param>
    /// <returns>The number of chunks.</returns>
    private static async Task<int> ExportAsync(Numbers n, string word, CancellationToken cancellationToken)
    {
        var creator = CompositionKit.CreateCreator(true);
        var text = string.Join(' ', Enumerable.Repeat(word, Repeats));
        var grid = new PdfGrid([PdfGridColumn.Star(1F), PdfGridColumn.Star(1F)], [new([new([PdfParagraph.Of(word)]), new([PdfParagraph.Of(word)])])]);
        _ = await PdfComposer.ComposeAsync(creator, CompositionKit.Compose(creator, Repeats * Pixels, PdfParagraph.Of(text), grid), null, cancellationToken);
        using var document = PdfDocumentReader.Open(creator.ToArray(), null);
        var chunking = new PdfChunkOptions { MaximumCharacters = n.I("chunk.maximum"), OverlapCharacters = n.I("chunk.overlap") };
        var pixels = new byte[Pixels * Pixels * (Channels + 1)];
        _ = PdfRasterFiles.FromPremultipliedBgra(pixels, n.I("raster.width"), n.I("raster.height"));
        _ = PdfRasterFiles.EncodePremultipliedBgra(pixels, n.I("encode.width"), n.I("encode.height"), n.I("encode.stride"), cancellationToken);
        var tables = new PdfTableReadOptions { ColumnTolerance = n.F("tables.tolerance"), Region = new(n.F("region.left"), n.F("region.top"), n.F("region.right"), n.F("region.bottom")) };
        _ = PdfTableReader.Read(document, tables, cancellationToken);
        return PdfDocumentChunker.Chunk(document, chunking, cancellationToken).Take(PageLimit + 1).Count();
    }

    /// <summary>A component of a size, with one place it may break.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="split">Where it may break.</param>
    private sealed class Sized(float width, float height, float split) : IPdfComponent
    {
        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => new(width, height) { BreakPoints = [split] };

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas) => canvas.FillRectangle(new(0F, 0F, 1F, 1F), PdfCanvasColor.Black);
    }

    /// <summary>A component that draws what it is told to.</summary>
    /// <param name="draw">What to draw.</param>
    private sealed class Drawn(Action<PdfComponentCanvas> draw) : IPdfComponent
    {
        /// <inheritdoc/>
        public PdfComponentSize Measure(PdfComponentMeasureContext context) => new(Pixels, Pixels);

        /// <inheritdoc/>
        public void Draw(PdfComponentCanvas canvas) => draw(canvas);
    }

    /// <summary>Breaks every word in its middle.</summary>
    private sealed class Halves : IPdfHyphenator
    {
        /// <inheritdoc/>
        public IReadOnlyList<int> FindBreaks(string word, string? language) => [word.Length >> 1];
    }

    /// <summary>The numbers of a document, one of which may be replaced.</summary>
    /// <param name="target">The name of the number to replace, or <see langword="null"/>.</param>
    /// <param name="value">What replaces it.</param>
    private sealed class Numbers(string? target, float value)
    {
        /// <summary>The usual value of each number, by name.</summary>
        private static readonly Dictionary<string, float> Usual = new(StringComparer.Ordinal)
        {
            ["style.size"] = 10F,
            ["border.width"] = 1F,
            ["run.size"] = 10F,
            ["paragraph.left"] = 2F,
            ["paragraph.right"] = 2F,
            ["paragraph.first"] = 2F,
            ["paragraph.before"] = 2F,
            ["paragraph.after"] = 2F,
            ["paragraph.leading"] = 1.2F,
            ["tab.position"] = 60F,
            ["frame.width"] = 80F,
            ["frame.height"] = 40F,
            ["frame.left"] = 1F,
            ["frame.top"] = 1F,
            ["frame.padding.left"] = 2F,
            ["frame.padding.top"] = 2F,
            ["frame.padding.right"] = 2F,
            ["frame.padding.bottom"] = 2F,
            ["frame.before"] = 2F,
            ["frame.after"] = 2F,
            ["rule.thickness"] = 1F,
            ["rule.before"] = 2F,
            ["rule.after"] = 2F,
            ["image.width"] = 20F,
            ["image.height"] = 20F,
            ["image.before"] = 2F,
            ["image.after"] = 2F,
            ["chart.height"] = 60F,
            ["chart.width"] = 80F,
            ["barcode.width"] = 60F,
            ["barcode.height"] = 20F,
            ["component.width"] = 30F,
            ["component.height"] = 30F,
            ["component.break"] = 10F,
            ["component.before"] = 2F,
            ["component.after"] = 2F,
            ["inline.width"] = 8F,
            ["inline.height"] = 8F,
            ["inline.offset"] = 1F,
            ["graphic.width"] = 8F,
            ["graphic.height"] = 8F,
            ["graphic.offset"] = 1F,
            ["field.width"] = 40F,
            ["field.height"] = 12F,
            ["field.length"] = 10F,
            ["field.size"] = 8F,
            ["list.start"] = 1F,
            ["list.indent"] = 22F,
            ["contents.minimum"] = 1F,
            ["contents.maximum"] = 3F,
            ["contents.indent"] = 10F,
            ["heading.level"] = 1F,
            ["page.width"] = 260F,
            ["page.height"] = 300F,
            ["margin.top"] = 20F,
            ["margin.bottom"] = 20F,
            ["margin.left"] = 20F,
            ["margin.right"] = 20F,
            ["margin.gutter"] = 1F,
            ["header.distance"] = 8F,
            ["footer.distance"] = 8F,
            ["page.number"] = 1F,
            ["columns.count"] = 2F,
            ["columns.gap"] = 6F,
            ["columns.width"] = 1F,
            ["compose.passes"] = 3F,
            ["cell.columns"] = 1F,
            ["cell.rows"] = 2F,
            ["column.fixed"] = 60F,
            ["column.star"] = 1F,
            ["row.height"] = 20F,
            ["grid.headers"] = 1F,
            ["grid.footers"] = 1F,
            ["grid.width"] = 150F,
            ["grid.before"] = 2F,
            ["grid.after"] = 2F,
            ["cell.padding.left"] = 2F,
            ["cell.padding.top"] = 2F,
            ["cell.padding.right"] = 2F,
            ["cell.padding.bottom"] = 2F,
            ["band.text"] = 8F,
            ["band.image"] = 8F,
            ["band.height"] = 20F,
            ["band.spacing"] = 4F,
            ["band.inset"] = 4F,
            ["band.rule"] = 1F,
            ["watermark.size"] = 20F,
            ["watermark.opacity"] = 0.5F,
            ["watermark.angle"] = 30F,
            ["watermark.x"] = 50F,
            ["watermark.y"] = 50F,
            ["background.band"] = 4F,
            ["background.x"] = 1F,
            ["background.y"] = 1F,
            ["background.width"] = 4F,
            ["background.height"] = 4F,
            ["template.number"] = 1F,
            ["flow.width"] = 300F,
            ["flow.height"] = 300F,
            ["flow.margin"] = 20F,
            ["flow.size"] = 10F,
            ["flow.leading"] = 1.4F,
            ["flow.number"] = 10F,
            ["flow.level"] = 1F,
            ["bookmark.level"] = 1F,
            ["code.size"] = 8F,
            ["code.leading"] = 1.2F,
            ["code.padding"] = 4F,
            ["code.indent"] = 4F,
            ["code.tabs"] = 4F,
            ["flowimage.width"] = 40F,
            ["flowrule.thickness"] = 1F,
            ["flowrule.width"] = 40F,
            ["flowrule.before"] = 2F,
            ["flowrule.after"] = 2F,
            ["table.headers"] = 1F,
            ["table.padding"] = 4F,
            ["table.size"] = 10F,
            ["table.width"] = 60F,
            ["table.sizing"] = 60F,
            ["cell.size"] = 10F,
            ["tablecell.rows"] = 2F,
            ["tablecell.columns"] = 1F,
            ["textrun.size"] = 10F,
            ["badge.size"] = 6F,
            ["tablerow.height"] = 30F,
            ["rich.padding"] = 4F,
            ["rich.size"] = 10F,
            ["rich.proportional"] = 1F,
            ["rich.relative"] = 0.4F,
            ["text.size"] = 10F,
            ["text.leading"] = 1.2F,
            ["box.x"] = 10F,
            ["box.y"] = 10F,
            ["box.width"] = 100F,
            ["box.height"] = 100F,
            ["canvas.width"] = 200F,
            ["canvas.height"] = 200F,
            ["wrap.size"] = 10F,
            ["wrap.width"] = 100F,
            ["chunk.maximum"] = 50F,
            ["chunk.overlap"] = 10F,
            ["tables.tolerance"] = 3F,
            ["region.left"] = 0F,
            ["region.top"] = 0F,
            ["region.right"] = 500F,
            ["region.bottom"] = 500F,
            ["svg.length"] = 1000F,
            ["svg.elements"] = 100F,
            ["svg.depth"] = 8F,
            ["svg.commands"] = 100F,
            ["markdown.nesting"] = 8F,
            ["paragraph.outline"] = 1F,
            ["hyphen.word"] = 5F,
            ["hyphen.before"] = 2F,
            ["hyphen.after"] = 2F,
            ["link.page"] = 1F,
            ["part.level"] = 1F,
            ["chart.value"] = 3F,
            ["chart.before"] = 2F,
            ["chart.after"] = 2F,
            ["barcode.before"] = 2F,
            ["barcode.after"] = 2F,
            ["pen.width"] = 1F,
            ["pen.dash"] = 2F,
            ["line.x"] = 1F,
            ["drawn.size"] = 6F,
            ["drawn.x"] = 1F,
            ["path.x"] = 2F,
            ["path.radius"] = 1F,
            ["measure.size"] = 6F,
            ["table.style.padding"] = 4F,
            ["canvas.size"] = 10F,
            ["canvas.x"] = 10F,
            ["canvas.y"] = 10F,
            ["raster.width"] = 4F,
            ["raster.height"] = 4F,
            ["encode.width"] = 4F,
            ["encode.height"] = 4F,
            ["encode.stride"] = 16F,
        };

        /// <summary>Gets the name of the number replaced.</summary>
        internal string? Target => target;

        /// <summary>Gets what replaces it.</summary>
        internal float Value => value;

        /// <summary>Gets the names asked for.</summary>
        internal List<string> Names { get; } = [];

        /// <summary>Gets a number.</summary>
        /// <param name="name">Its name.</param>
        /// <returns>The value to use.</returns>
        internal float F(string name)
        {
            Names.Add(name);
            return name == target ? value : Usual[name];
        }

        /// <summary>Gets a whole number.</summary>
        /// <param name="name">Its name.</param>
        /// <returns>The value to use; an odd value that is not a whole number stands for one at the same end of the range.</returns>
        internal int I(string name)
        {
            Names.Add(name);
            if (name != target)
            {
                return (int)Usual[name];
            }

            return float.IsNaN(value) ? int.MinValue : (int)Math.Clamp((double)value, int.MinValue, int.MaxValue);
        }
    }
}
