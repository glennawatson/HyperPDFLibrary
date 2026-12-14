// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Barcodes;
using HyperPdfLibrary.Charts;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>The blocks of a generated composition.</summary>
internal sealed partial class RandomComposition
{
    /// <summary>The deepest a block or note may nest.</summary>
    private const int Depth = 2;

    /// <summary>The most nested blocks in an item, cell or frame.</summary>
    private const int MaximumChildren = 3;

    /// <summary>The number of block makers that nest no further content.</summary>
    private const int LeafBlocks = 8;

    /// <summary>The fewest words in a long paragraph.</summary>
    private const int FewestWords = 30;

    /// <summary>The most words in a long paragraph.</summary>
    private const int MostWords = 200;

    /// <summary>Every so many words of a long paragraph is a long one.</summary>
    private const int LongWordEvery = 7;

    /// <summary>The kind of carried row that has no cells.</summary>
    private const int EmptyRow = 2;

    /// <summary>The height of a generated image in pixels.</summary>
    private const int ImageRows = 2;

    /// <summary>The row counts of a grid, some long enough to cross pages.</summary>
    private static readonly int[] RowCounts = [3, 1, 8, 20, 2];

    /// <summary>The fixed column widths.</summary>
    private static readonly float[] FixedWidths = [40F, 5F, 200F];

    /// <summary>The star column weights.</summary>
    private static readonly float[] StarWeights = [1F, 3F];

    /// <summary>The header row counts, one larger than the grid.</summary>
    private static readonly int[] HeaderCounts = [0, 1, 2, 30];

    /// <summary>The footer row counts.</summary>
    private static readonly int[] FooterCounts = [0, 1, 2];

    /// <summary>The cell spans, including none.</summary>
    private static readonly int[] Spans = [2, 3, 0];

    /// <summary>The rule thicknesses.</summary>
    private static readonly float[] Thicknesses = [0.75F, 0F, 4F];

    /// <summary>The spaces around rules, one past a page.</summary>
    private static readonly float[] RuleSpaces = [6F, 0F, 200F];

    /// <summary>The spaces around other blocks.</summary>
    private static readonly float[] Spaces = [0F, 8F];

    /// <summary>The list start numbers.</summary>
    private static readonly int[] Starts = [1, 0, 27, 4000, -3];

    /// <summary>The list number suffixes.</summary>
    private static readonly string[] Suffixes = [".", ")", string.Empty];

    /// <summary>The list bullets.</summary>
    private static readonly string[] Bullets = ["•", "-", string.Empty];

    /// <summary>The list indents.</summary>
    private static readonly float[] Indents = [22F, 0F, 90F];

    /// <summary>The grid widths.</summary>
    private static readonly float[] GridWidths = [120F, 20F, 900F];

    /// <summary>The minimum row heights.</summary>
    private static readonly float[] RowHeights = [30F, 300F];

    /// <summary>The frame widths.</summary>
    private static readonly float[] FrameWidths = [80F, 10F, 600F];

    /// <summary>The frame heights.</summary>
    private static readonly float[] FrameHeights = [40F, 5F, 700F];

    /// <summary>The frame offsets from the left.</summary>
    private static readonly float[] FrameLefts = [0F, 20F, -10F];

    /// <summary>The frame offsets from the top.</summary>
    private static readonly float[] FrameTops = [0F, 30F, 500F];

    /// <summary>The image sides.</summary>
    private static readonly float[] ImageSides = [30F, 500F];

    /// <summary>The chart heights.</summary>
    private static readonly float[] ChartHeights = [90F, 20F, 600F];

    /// <summary>The chart widths.</summary>
    private static readonly float[] ChartWidths = [100F, 800F];

    /// <summary>The chart values.</summary>
    private static readonly double[] ChartValues = [1, -3.5, 0, 1200];

    /// <summary>The barcode widths.</summary>
    private static readonly float[] BarcodeWidths = [90F, 20F, 500F];

    /// <summary>The barcode heights.</summary>
    private static readonly float[] BarcodeHeights = [40F, 10F, 500F];

    /// <summary>The contents levels.</summary>
    private static readonly int[] MaximumLevels = [3, 1, 6];

    /// <summary>The captioned kinds.</summary>
    private static readonly string[] CaptionKinds = ["Figure", "Table", string.Empty];

    /// <summary>The kinds a list of captions may ask for.</summary>
    private static readonly string[] ListedKinds = ["Figure", "Table", "Map"];

    /// <summary>The caption separators.</summary>
    private static readonly string[] Separators = [": ", ". ", string.Empty];

    /// <summary>The image pixel widths.</summary>
    private static readonly int[] PixelScales = [1, 40];

    /// <summary>Makes each kind of block, those that nest nothing first.</summary>
    private static readonly Func<RandomComposition, int, PdfBlock>[] BlockMakers =
    [
        static (b, depth) => b.MakeParagraph(depth),
        static (b, _) => PdfParagraph.Heading(b._choices.Between(1, MaximumChildren + 1), b.MakeText()),
        static (b, _) => new PdfRule { Thickness = b._choices.Pick(Thicknesses), SpaceBefore = b._choices.Pick(RuleSpaces) },
        static (b, _) => b.MakeImageBlock(),
        static (b, _) => b._choices.Flag() ? PdfPageBreak.Instance : PdfColumnBreak.Instance,
        static (b, _) => b.MakeChart(),
        static (b, _) => b.MakeBarcode(),
        static (b, _) => b.MakeCustom(),
        static (b, depth) => b.MakeList(depth),
        static (b, depth) => b.MakeGrid(depth),
        static (b, depth) => b.MakeGrid(depth),
        static (b, depth) => b.MakeFrame(depth),
        static (b, depth) => b.MakeCaption(depth),
        static (b, _) => b.MakeContents(),
        static (b, _) => new PdfEndnoteList { Title = b._choices.Flag() ? "Endnotes" : null, TitleStyle = b._choices.Uncommon() ? CustomStyle : null },
        static (b, _) => b.MakeLongParagraph(),
        static (b, _) => b.MakeReferringParagraph(),
    ];

    /// <summary>The names layered blocks use.</summary>
    private string[] _layerNames = [];

    /// <summary>Makes a block, sometimes with a name, a layer, a column span or a file.</summary>
    /// <param name="depth">How deeply it is nested.</param>
    /// <returns>The block.</returns>
    private PdfBlock MakeBlock(int depth)
    {
        var block = BlockMakers[_choices.Next(depth >= Depth ? LeafBlocks : BlockMakers.Length)](this, depth);
        block = NameBlock(block);
        if (_choices.Rare())
        {
            block = block with { Layer = _choices.Pick(_layerNames) };
        }

        if (_choices.Rare())
        {
            block = block with { SpanColumns = true };
        }

        return _choices.Rare() && _choices.Rare() ? block with { AssociatedFiles = [MakeAttachment()] } : block;
    }

    /// <summary>Makes a named paragraph that shows the text of another named block, which may show this one's back.</summary>
    /// <returns>The paragraph.</returns>
    private PdfParagraph MakeReferringParagraph()
    {
        _ids++;
        var target = $"id{_choices.Between(1, _ids + 1)}";
        var display = _choices.Flag() ? PdfReferenceDisplay.Text : PdfReferenceDisplay.Label;
        return new([new PdfRun("See "), new PdfCrossReference(target) { Display = display }]) { Id = $"id{_ids}" };
    }

    /// <summary>Gives a block a name now and then, which is occasionally used twice.</summary>
    /// <param name="block">The block.</param>
    /// <returns>The block, perhaps named.</returns>
    private PdfBlock NameBlock(PdfBlock block)
    {
        if (!_choices.Uncommon())
        {
            return block;
        }

        _ids++;
        return block with { Id = _choices.Rare() ? "id1" : $"id{_ids}" };
    }

    /// <summary>Makes a paragraph.</summary>
    /// <param name="depth">How deeply it is nested.</param>
    /// <returns>The paragraph.</returns>
    private PdfParagraph MakeParagraph(int depth) => new(MakeInlines(depth))
    {
        Style = _choices.Uncommon() ? CustomStyle : null,
        Format = _choices.Uncommon() ? MakeParagraphFormat() : null,
        CharacterFormat = _choices.Rare() ? MakeCharacterFormat() : null,
    };

    /// <summary>Makes a paragraph long enough to break across pages and columns.</summary>
    /// <returns>The paragraph.</returns>
    private PdfParagraph MakeLongParagraph()
    {
        var words = _choices.Between(FewestWords, MostWords);
        var text = string.Join(' ', Enumerable.Range(1, words).Select(static i => i % LongWordEvery == 0 ? "extraordinarily" : "word"));
        return new([new PdfRun(text), .. MakeInlines(Depth)]) { Format = _choices.Flag() ? MakeParagraphFormat() : null };
    }

    /// <summary>Makes a list.</summary>
    /// <param name="depth">How deeply it is nested.</param>
    /// <returns>The list.</returns>
    private PdfList MakeList(int depth)
    {
        var items = new PdfListItem[_choices.Next(MaximumChildren + 1)];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = new(MakeChildren(depth));
        }

        return new(_choices.Flag() ? PdfListKind.Bullet : PdfListKind.Numbered, items)
        {
            NumberFormat = MakeNumberFormat(),
            Start = _choices.Pick(Starts),
            NumberSuffix = _choices.Pick(Suffixes),
            Bullet = _choices.Pick(Bullets),
            Indent = _choices.Pick(Indents),
            Style = _choices.Rare() ? CustomStyle : null,
        };
    }

    /// <summary>Makes a few nested blocks.</summary>
    /// <param name="depth">How deeply the container is nested.</param>
    /// <returns>The blocks.</returns>
    private List<PdfBlock> MakeChildren(int depth)
    {
        var blocks = new List<PdfBlock>();
        var count = _choices.Next(MaximumChildren);
        for (var j = 0; j < count; j++)
        {
            blocks.Add(MakeBlock(depth + 1));
        }

        return blocks;
    }

    /// <summary>Makes a grid with spans, header, footer and group rows and carried totals.</summary>
    /// <param name="depth">How deeply it is nested.</param>
    /// <returns>The grid.</returns>
    private PdfGrid MakeGrid(int depth)
    {
        var columns = new PdfGridColumn[_choices.Between(1, MaximumChildren + 1)];
        for (var i = 0; i < columns.Length; i++)
        {
            columns[i] = _choices.Uncommon() ? PdfGridColumn.Fixed(_choices.Pick(FixedWidths)) : PdfGridColumn.Star(_choices.Pick(StarWeights));
        }

        var rows = new PdfGridRow[_choices.Pick(RowCounts)];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = MakeRow(columns.Length, depth, rows.Length > MaximumBlocks);
        }

        return MakeGridSettings(new(columns, rows));
    }

    /// <summary>Gives a grid its header, footer, borders, padding and callbacks.</summary>
    /// <param name="grid">The grid.</param>
    /// <returns>The finished grid.</returns>
    private PdfGrid MakeGridSettings(PdfGrid grid) => grid with
    {
        HeaderRows = _choices.Pick(HeaderCounts),
        FooterRows = _choices.Pick(FooterCounts),
        RepeatFooterRows = !_choices.Uncommon(),
        KeepGroupsTogether = _choices.Flag(),
        Lines = _choices.Flag() ? MakeSide() : null,
        CellPadding = _choices.Pick(PdfInsets.Symmetric(Spaces[1], Spaces[1]), PdfInsets.None, PdfInsets.Uniform(Indents[0])),
        VerticalAlignment = MakeVerticalAlignment(),
        Width = _choices.Uncommon() ? _choices.Pick(GridWidths) : null,
        Alignment = MakeAlignment(),
        Summary = _choices.Uncommon() ? "Summary" : null,
        CarriedForward = _choices.Uncommon() ? MakeRowCallback(grid.Columns.Count) : null,
        BroughtForward = _choices.Uncommon() ? MakeRowCallback(grid.Columns.Count) : null,
    };

    /// <summary>Makes a vertical alignment.</summary>
    /// <returns>The alignment.</returns>
    private PdfVerticalAlignment MakeVerticalAlignment() => _choices.Pick(PdfVerticalAlignment.Top, PdfVerticalAlignment.Middle, PdfVerticalAlignment.Bottom);

    /// <summary>Makes a callback that makes a carried row, sometimes the wrong size or one that throws.</summary>
    /// <param name="columns">The column count.</param>
    /// <returns>The callback.</returns>
    private Func<PdfGridPageContext, PdfGridRow> MakeRowCallback(int columns)
    {
        var mode = _choices.Next(MaximumChildren + 1);
        return context => mode switch
        {
            0 => PdfGridRow.Of([.. Enumerable.Range(0, columns).Select(_ => $"{context.PageIndex}")]),
            1 => new([new PdfGridCell([PdfParagraph.Of("Carried")]) { ColumnSpan = columns }]),
            EmptyRow => new([]),
            _ => throw new InvalidOperationException("No total."),
        };
    }

    /// <summary>Makes a row.</summary>
    /// <param name="columns">The column count.</param>
    /// <param name="depth">How deeply the grid is nested.</param>
    /// <param name="simple">Whether to keep cells simple, for long grids.</param>
    /// <returns>The row.</returns>
    private PdfGridRow MakeRow(int columns, int depth, bool simple)
    {
        var cells = new List<PdfGridCell>();
        for (var i = 0; i < columns; i++)
        {
            cells.Add(MakeCell(depth, simple));
        }

        return new(cells)
        {
            MinHeight = _choices.Rare() ? _choices.Pick(RowHeights) : 0F,
            Shading = _choices.Rare() ? MakeColor() : null,
            KeepWithNext = _choices.Rare(),
            IsGroupHeading = _choices.Rare(),
        };
    }

    /// <summary>Makes a cell.</summary>
    /// <param name="depth">How deeply the grid is nested.</param>
    /// <param name="simple">Whether to keep the cell simple.</param>
    /// <returns>The cell.</returns>
    private PdfGridCell MakeCell(int depth, bool simple)
    {
        var blocks = new List<PdfBlock> { PdfParagraph.Of(MakeText()) };
        if (!simple && _choices.Uncommon())
        {
            blocks.Add(MakeBlock(depth + 1));
        }

        if (_choices.Rare() && _choices.Flag())
        {
            blocks.Add(MakeLongParagraph());
        }

        return MakeCellSettings(new(_choices.Rare() ? [] : blocks));
    }

    /// <summary>Gives a cell its spans, borders, padding, shading and alignment.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>The finished cell.</returns>
    private PdfGridCell MakeCellSettings(PdfGridCell cell) => cell with
    {
        ColumnSpan = _choices.Rare() ? _choices.Pick(Spans) : 1,
        RowSpan = _choices.Rare() ? _choices.Pick(Spans) : 1,
        Borders = _choices.Rare() ? MakeBorders() : null,
        Padding = _choices.Rare() ? PdfInsets.Uniform(1F) : null,
        Shading = _choices.Rare() ? MakeColor() : null,
        VerticalAlignment = _choices.Rare() ? MakeVerticalAlignment() : null,
    };

    /// <summary>Makes a frame.</summary>
    /// <param name="depth">How deeply it is nested.</param>
    /// <returns>The frame.</returns>
    private PdfFrame MakeFrame(int depth)
    {
        var blocks = MakeChildren(depth);
        blocks.Insert(0, PdfParagraph.Of(MakeText()));
        return MakeFrameSettings(new(blocks));
    }

    /// <summary>Gives a frame its position, wrapping, size and look.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The finished frame.</returns>
    private PdfFrame MakeFrameSettings(PdfFrame frame) => frame with
    {
        Position = _choices.Pick(PdfFramePosition.Flow, PdfFramePosition.Margin, PdfFramePosition.Page),
        Wrap = _choices.Pick(PdfFrameWrap.TopAndBottom, PdfFrameWrap.None, PdfFrameWrap.Left, PdfFrameWrap.Right),
        Width = _choices.Uncommon() ? null : _choices.Pick(FrameWidths),
        Height = _choices.Uncommon() ? _choices.Pick(FrameHeights) : null,
        Left = _choices.Pick(FrameLefts),
        Top = _choices.Pick(FrameTops),
        Alignment = MakeAlignment(),
        Borders = _choices.Uncommon() ? MakeBorders() : PdfBorders.None,
        Padding = _choices.Uncommon() ? PdfInsets.Uniform(Spaces[1]) : PdfInsets.None,
        Shading = _choices.Uncommon() ? MakeColor() : null,
        SpaceBefore = _choices.Pick(Spaces),
        SpaceAfter = _choices.Pick(Spaces),
    };

    /// <summary>Makes a captioned block.</summary>
    /// <param name="depth">How deeply it is nested.</param>
    /// <returns>The caption.</returns>
    private PdfCaption MakeCaption(int depth)
    {
        if (_choices.Rare())
        {
            var content = MakeBlock(depth + 1);
            return _choices.Flag() ? PdfCaption.Figure(content, "A figure") : PdfCaption.Table(content, "A table");
        }

        return new(_choices.Pick(CaptionKinds), MakeInlines(depth + 1))
        {
            Content = _choices.Uncommon() ? null : MakeBlock(depth + 1),
            Position = _choices.Flag() ? PdfCaptionPosition.Below : PdfCaptionPosition.Above,
            NumberBySection = _choices.Flag(),
            NumberFormat = MakeNumberFormat(),
            Separator = _choices.Pick(Separators),
            Style = _choices.Rare() ? CustomStyle : null,
        };
    }

    /// <summary>Makes a table of contents or a list of captions.</summary>
    /// <returns>The block.</returns>
    private PdfTableOfContents MakeContents()
    {
        if (_choices.Rare())
        {
            return _choices.Flag()
                ? PdfTableOfContents.ForHeadings("Contents", _choices.Pick(MaximumLevels))
                : PdfTableOfContents.ForCaptions(null, _choices.Pick(ListedKinds));
        }

        return new()
        {
            Title = _choices.Flag() ? "Contents" : null,
            TitleStyle = _choices.Uncommon() ? CustomStyle : null,
            MinimumLevel = _choices.Flag() ? 1 : MaximumChildren,
            MaximumLevel = _choices.Pick(MaximumLevels),
            CaptionKind = _choices.Uncommon() ? _choices.Pick(ListedKinds) : null,
            Leader = _choices.Pick(PdfTabLeader.Dots, PdfTabLeader.None, PdfTabLeader.Dashes, PdfTabLeader.Line),
            LevelIndent = _choices.Pick(Indents),
            ShowPageNumbers = !_choices.Uncommon(),
            Links = !_choices.Uncommon(),
            EntryStyle = _choices.Rare() ? CustomStyle : null,
        };
    }

    /// <summary>Makes an image block.</summary>
    /// <returns>The block.</returns>
    private PdfImageBlock MakeImageBlock() => new(MakeImage())
    {
        Width = _choices.Uncommon() ? _choices.Pick(ImageSides) : null,
        Height = _choices.Uncommon() ? _choices.Pick(ImageSides) : null,
        AlternativeText = _choices.Flag() ? "A picture" : null,
        Alignment = MakeAlignment(),
        SpaceBefore = _choices.Pick(Spaces),
        SpaceAfter = _choices.Pick(Spaces),
    };

    /// <summary>Makes a small colour image.</summary>
    /// <returns>The image.</returns>
    private PdfCreatedImage MakeImage()
    {
        const int Components = 3;
        var width = _choices.Between(1, MaximumChildren) * _choices.Pick(PixelScales);
        var pixels = new byte[width * ImageRows * Components];
        pixels.AsSpan().Fill((byte)_choices.Next(byte.MaxValue));
        return Creator.AddRaster(new(PdfRasterFormat.Rgb24, width, ImageRows, pixels), PdfImageOptions.Default, CancellationToken.None);
    }

    /// <summary>Makes a chart.</summary>
    /// <returns>The block.</returns>
    private PdfChartBlock MakeChart()
    {
        var categories = new string[_choices.Between(1, MaximumChildren)];
        for (var i = 0; i < categories.Length; i++)
        {
            categories[i] = $"C{i}";
        }

        var kind = _choices.Pick(PdfChartKind.Column, PdfChartKind.Bar, PdfChartKind.Line, PdfChartKind.Area, PdfChartKind.Pie);
        var series = new PdfChartSeries[_choices.Between(1, MaximumChildren)];
        for (var i = 0; i < series.Length; i++)
        {
            var values = new double[categories.Length];
            for (var j = 0; j < values.Length; j++)
            {
                // Area and pie charts refuse negative values.
                values[j] = Math.Abs(_choices.Pick(ChartValues));
            }

            series[i] = new($"S{i}", values);
        }

        return new(new(kind, "Sales", categories, series), _choices.Pick(ChartHeights))
        {
            Width = _choices.Uncommon() ? _choices.Pick(ChartWidths) : null,
            Style = _choices.Uncommon() ? new(Family.Regular, BodySizes[0]) { ShowValues = _choices.Flag(), ShowLegend = _choices.Flag() } : null,
            AlternativeText = _choices.Uncommon() ? "Chart of sales" : null,
            Alignment = MakeAlignment(),
            SpaceAfter = _choices.Pick(Spaces),
        };
    }

    /// <summary>Makes a barcode.</summary>
    /// <returns>The block.</returns>
    private PdfBarcodeBlock MakeBarcode()
    {
        var barcode = _choices.Pick<Func<PdfBarcode>>(
            static () => PdfBarcode.CreateCode39("ABC-123"),
            static () => PdfBarcode.CreateCode128("Fuzz123"),
            static () => PdfBarcode.CreateInterleaved2Of5("1234"),
            static () => PdfBarcode.CreateEan13("400638133393"),
            static () => PdfBarcode.CreateQr("fuzz", PdfQrErrorCorrection.Medium),
            static () => PdfBarcode.CreateDataMatrix("fuzz"))();
        return new(barcode, _choices.Pick(BarcodeWidths), _choices.Pick(BarcodeHeights))
        {
            Style = _choices.Uncommon() ? new(MakeColor(), _choices.Flag() ? PdfCanvasColor.White : null) : null,
            AlternativeText = _choices.Uncommon() ? "Code" : null,
            Alignment = MakeAlignment(),
        };
    }

    /// <summary>Makes a custom drawing block.</summary>
    /// <returns>The block.</returns>
    private PdfCustomBlock MakeCustom() => new(MakeComponent())
    {
        AlternativeText = _choices.Flag() ? "A drawing" : null,
        Alignment = MakeAlignment(),
        SpaceBefore = _choices.Pick(Spaces),
        SpaceAfter = _choices.Pick(Spaces),
    };

    /// <summary>Makes a drawing component: a custom one or an SVG picture.</summary>
    /// <returns>The component.</returns>
    private IPdfComponent MakeComponent()
    {
        if (_choices.Uncommon())
        {
            return PdfSvgImage.Parse(RandomSvg.Create(_choices));
        }

        var size = _choices.Next(RandomComponent.Sizes);
        var shape = _choices.Next(RandomComponent.Shapes);
        return new RandomComponent(size, shape, Family.Regular, MakeImage(), PdfSvgImage.Parse(RandomSvg.Create(_choices)));
    }
}
