// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <content>Page furniture and tables.</content>
internal sealed partial class RandomFlow
{
    /// <summary>The most columns of a table.</summary>
    private const int MaximumColumns = 4;

    /// <summary>The most rows of a table.</summary>
    private const int MaximumRows = 14;

    /// <summary>The columns or rows a spanning cell takes.</summary>
    private const int Span = 2;

    /// <summary>A sizing rule of fixed points.</summary>
    private const int FixedSizing = 1;

    /// <summary>A sizing rule of a share of the spare width.</summary>
    private const int SharedSizing = 2;

    /// <summary>The opacities of a watermark.</summary>
    private static readonly float[] Opacities = [1F, 0.5F];

    /// <summary>The kinds of cell.</summary>
    private enum CellKind
    {
        /// <summary>Plain text.</summary>
        Text = 0,

        /// <summary>Styled runs.</summary>
        Runs = 1,

        /// <summary>A picture.</summary>
        Image = 2,

        /// <summary>A picture with text.</summary>
        Captioned = 3,

        /// <summary>Program code.</summary>
        Code = 4,

        /// <summary>Several blocks.</summary>
        Blocks = 5,
    }

    /// <summary>Makes the furniture of the pages.</summary>
    /// <returns>The template.</returns>
    private PdfPageTemplate MakeTemplate() => new()
    {
        Header = MakeBand(),
        Footer = MakeBand(),
        DifferentFirstPage = _choices.Flag(),
        FirstPageHeader = MakeBand(),
        FirstPageFooter = MakeBand(),
        DifferentOddAndEven = _choices.Flag(),
        EvenPageHeader = MakeBand(),
        EvenPageFooter = MakeBand(),
        Background = _choices.Flag() ? MakeBackground() : null,
        FirstPageBackground = _choices.Flag() ? MakeBackground() : null,
        Watermark = _choices.Flag() ? MakeWatermark() : null,
        FirstPageNumber = _choices.Uncommon() ? _choices.Next(MaximumRows) : null,
    };

    /// <summary>Makes a header or footer, or none.</summary>
    /// <returns>The band.</returns>
    private PdfPageBand? MakeBand()
    {
        if (_choices.Flag())
        {
            return null;
        }

        var items = new PdfPageBandItem[_choices.Next(MaximumItems + 1)];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = MakeBandItem();
        }

        return new(items)
        {
            Height = _choices.Flag() ? Extent(Sizes) : Extent(Extents),
            Spacing = Extent(Margins),
            Rule = _choices.Flag() ? MakeStroke() : null,
            Background = _choices.Flag() ? Color() : null,
            BackgroundToEdge = _choices.Flag(),
            Inset = _choices.Uncommon() ? Extent(Margins) : null,
        };
    }

    /// <summary>Makes text or a picture for a header or footer.</summary>
    /// <returns>The item.</returns>
    private PdfPageBandItem MakeBandItem()
    {
        if (_choices.Uncommon())
        {
            return new PdfPageBandImage(_image) { Height = _choices.Flag() ? Extent(Sizes) : null, Alignment = Alignment() };
        }

        return new PdfPageBandText(Text())
        {
            Font = _choices.Uncommon() ? _other : null,
            FontSize = _choices.Uncommon() ? Extent(Sizes) : null,
            Color = _choices.Uncommon() ? Color() : null,
            Alignment = Alignment(),
        };
    }

    /// <summary>Makes a page background.</summary>
    /// <returns>The background.</returns>
    private PdfPageBackground MakeBackground() => new()
    {
        Color = _choices.Flag() ? Color() : null,
        Bands = _choices.Flag() ? [new((PdfPageEdge)_choices.Next((int)PdfPageEdge.Right + 1), Extent(Sizes), Color())] : [],
        Rectangles = _choices.Flag() ? [new(Extent(Margins), Extent(Margins), _choices.Rare() ? _choices.Pick(Odd) : Extent(Extents), Extent(Extents), Color())] : [],
    };

    /// <summary>Makes a watermark of text or a picture.</summary>
    /// <returns>The watermark.</returns>
    private PdfWatermark MakeWatermark()
    {
        var mark = _choices.Flag() ? PdfWatermark.FromText("Draft") : PdfWatermark.FromImage(_image);
        return mark with
        {
            Font = _choices.Uncommon() ? _other : null,
            FontSize = Extent(Sizes),
            Color = Color(),
            ImageWidth = _choices.Flag() ? Extent(Extents) : null,
            Opacity = _choices.Pick(Opacities),
            Angle = _choices.Flag() ? 0F : Extent(Extents),
            CenterX = _choices.Uncommon() ? Extent(Extents) : null,
            CenterY = _choices.Uncommon() ? Extent(Extents) : null,
            Placement = (PdfWatermarkPlacement)_choices.Next((int)PdfWatermarkPlacement.InFront + 1),
            Pages = (PdfPageSelection)_choices.Next((int)PdfPageSelection.Even + 1),
        };
    }

    /// <summary>Makes a table, with spans, rich cells and sized columns.</summary>
    /// <returns>The table.</returns>
    private PdfFlowTable MakeTable()
    {
        var columns = _choices.Between(1, MaximumColumns);
        var table = new PdfFlowTable(MakeRows(columns))
        {
            HeaderRows = _choices.Next(MaximumColumns),
            ColumnWidths = _choices.Uncommon() ? MakeWidths(columns) : [],
            ColumnSizing = _choices.Uncommon() ? MakeSizing(columns) : [],
            FillAvailableWidth = _choices.Flag(),
            ColumnAlignments = _choices.Flag() ? [Alignment()] : [],
            CellPadding = _choices.Flag() ? PdfFlowTable.DefaultPadding : Extent(Margins),
            Border = MakeBorder(),
            BorderMode = (PdfTableBorderMode)_choices.Next((int)PdfTableBorderMode.Horizontal + 1),
            BodyFont = _choices.Uncommon() ? _other : null,
            HeaderFont = _choices.Uncommon() ? _other : null,
            FontSize = _choices.Uncommon() ? Extent(Sizes) : null,
            TextColor = Color(),
            FallbackFonts = _choices.Uncommon() ? [_other] : null,
        };
        return _choices.Uncommon() ? table.WithStyle(PdfFlowTableStyle.Report, default) : table;
    }

    /// <summary>Makes a pen for borders, or none.</summary>
    /// <returns>The pen.</returns>
    private PdfStroke? MakeBorder() => _choices.Flag() ? MakeStroke() : null;

    /// <summary>Makes the rows of a table, all plain or all with rich cells.</summary>
    /// <param name="columns">The number of columns.</param>
    /// <returns>The rows.</returns>
    private PdfTableRow[] MakeRows(int columns)
    {
        var rows = new PdfTableRow[_choices.Between(1, _choices.Uncommon() ? MaximumRows + MaximumRows : MaximumColumns)];
        var rich = _choices.Flag();
        for (var r = 0; r < rows.Length; r++)
        {
            var spans = rich && columns > 1 && _choices.Uncommon();
            var cells = new PdfTableCell[spans ? columns - 1 : columns];
            for (var c = 0; c < cells.Length; c++)
            {
                cells[c] = rich ? MakeCell() : new(Text());
            }

            if (spans)
            {
                cells[0] = cells[0] with { ColumnSpan = Span };
            }

            rows[r] = new(cells) { Height = _choices.Rare() ? Extent(Extents) : null };
        }

        return rows;
    }

    /// <summary>Makes widths for the first columns, some left to size themselves.</summary>
    /// <param name="columns">The number of columns.</param>
    /// <returns>The widths.</returns>
    private float[] MakeWidths(int columns)
    {
        var widths = new float[_choices.Between(1, columns)];
        for (var i = 0; i < widths.Length; i++)
        {
            widths[i] = _choices.Flag() ? 0F : Extent(Extents);
        }

        return widths;
    }

    /// <summary>Makes sizing rules for the first columns.</summary>
    /// <param name="columns">The number of columns.</param>
    /// <returns>The rules.</returns>
    private PdfTableColumnWidth[] MakeSizing(int columns)
    {
        var sizing = new PdfTableColumnWidth[_choices.Between(1, columns)];
        for (var i = 0; i < sizing.Length; i++)
        {
            sizing[i] = _choices.Next(MaximumItems) switch
            {
                FixedSizing => PdfTableColumnWidth.Fixed(_choices.Pick(Extents)),
                SharedSizing => PdfTableColumnWidth.Proportional(_choices.Pick(Spacings)),
                _ => PdfTableColumnWidth.Auto,
            };
        }

        return sizing;
    }

    /// <summary>Makes a cell of text, runs, a picture, code or blocks.</summary>
    /// <returns>The cell.</returns>
    private PdfTableCell MakeCell()
    {
        var kind = (CellKind)_choices.Next((int)CellKind.Blocks + 1);
        var cell = kind switch
        {
            CellKind.Runs => PdfTableCell.FromRuns(new PdfTextRun(Text()), MakeRun()),
            CellKind.Image => new PdfTableCell(MakeImage()),
            CellKind.Captioned => new PdfTableCell(MakeImage(), Text()),
            CellKind.Code => new PdfTableCell(MakeCode()),
            CellKind.Blocks => new PdfTableCell([MakeHeading(), new PdfFlowParagraph(Text()), MakeImage(), MakeCode(), MakeRule()]),
            _ => new PdfTableCell(Text()),
        };
        return cell with
        {
            Alignment = _choices.Uncommon() ? Alignment() : null,
            RowSpan = _choices.Rare() ? Span : 1,
            Font = _choices.Uncommon() ? _other : null,
            FallbackFonts = _choices.Rare() ? [_other] : null,
            FontSize = _choices.Rare() ? Extent(Sizes) : null,
            TextColor = _choices.Uncommon() ? Color() : null,
            BackgroundColor = _choices.Uncommon() ? Color() : null,
        };
    }

    /// <summary>Makes a run of text in its own style.</summary>
    /// <returns>The run.</returns>
    private PdfTextRun MakeRun() => new(Text()) { Font = _choices.Uncommon() ? _other : null, FontSize = _choices.Uncommon() ? Extent(Sizes) : null, Color = _choices.Uncommon() ? Color() : null };
}
