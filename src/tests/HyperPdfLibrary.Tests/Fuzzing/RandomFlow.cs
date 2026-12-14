// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Builds flow documents from a tape of choices: every block, page furniture and table cell, mostly with usable values and
/// now and then with one the creator must refuse.
/// </summary>
internal sealed partial class RandomFlow
{
    /// <summary>The most blocks.</summary>
    private const int MaximumBlocks = 12;

    /// <summary>The most heading level, one past what a document outlines.</summary>
    private const int Levels = 7;

    /// <summary>The most items of page furniture.</summary>
    private const int MaximumItems = 3;

    /// <summary>The number of colours.</summary>
    private const int Colors = 0x1000000;

    /// <summary>The height of the picture in pixels.</summary>
    private const int PictureHeight = 2;

    /// <summary>The widths of the picture in pixels.</summary>
    private static readonly int[] PictureWidths = [2, 40];

    /// <summary>The page widths.</summary>
    private static readonly float[] PageWidths = [300F, 595F, 160F, 90F];

    /// <summary>The page heights.</summary>
    private static readonly float[] PageHeights = [300F, 842F, 160F, 100F];

    /// <summary>The margins.</summary>
    private static readonly float[] Margins = [20F, 36F, 0F, 6F];

    /// <summary>Text sizes.</summary>
    private static readonly float[] Sizes = [10F, 8F, 14F, 30F];

    /// <summary>Line spacings.</summary>
    private static readonly float[] Spacings = [1.4F, 1F, 2F];

    /// <summary>Extents used for heights, widths and offsets.</summary>
    private static readonly float[] Extents = [24F, 4F, 60F, 150F, 400F, 1F];

    /// <summary>Values the creator has to refuse or cope with.</summary>
    private static readonly float[] Odd = [0F, -1F, float.NaN, float.PositiveInfinity, 5000F];

    /// <summary>Text of every kind the layout has to wrap.</summary>
    private static readonly string[] Texts =
    [
        "Plain words that run on for a while so that lines have to wrap somewhere along the way.", "Short", string.Empty, " ", "two\nlines", "tab\there",
        "Averyveryveryveryveryveryveryveryveryveryverylongwordwithnoplacetobreakitatall", "Unicode café αβ 中文 😀",
        "trailing newline\r\n", "Page {page} of {pages}", "{section-page}/{section-pages} {unknown}",
    ];

    /// <summary>The decisions.</summary>
    private readonly Choices _choices;

    /// <summary>A face.</summary>
    private readonly PdfCanvasFont _font;

    /// <summary>A second face.</summary>
    private readonly PdfCanvasFont _other;

    /// <summary>A picture.</summary>
    private readonly PdfCreatedImage _image;

    /// <summary>Initializes a new instance of the <see cref="RandomFlow"/> class.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="creator">The document being written.</param>
    /// <param name="cancellationToken">Cancels making the picture.</param>
    internal RandomFlow(Choices choices, PdfDocumentCreator creator, CancellationToken cancellationToken)
    {
        _choices = choices;
        _font = creator.EmbedBundledFont(PdfBundledFontFamily.Sans, false, false);
        _other = creator.EmbedBundledFont(PdfBundledFontFamily.Serif, true, false);
        var width = choices.Pick(PictureWidths);
        _image = creator.AddRaster(new(PdfRasterFormat.Gray8, width, PictureHeight, new byte[width * PictureHeight]), PdfImageOptions.Default, cancellationToken);
    }

    /// <summary>The kinds of block.</summary>
    private enum BlockKind
    {
        /// <summary>Wrapped text.</summary>
        Paragraph = 0,

        /// <summary>A section heading.</summary>
        Heading = 1,

        /// <summary>A picture.</summary>
        Image = 2,

        /// <summary>Program code.</summary>
        Code = 3,

        /// <summary>A line.</summary>
        Rule = 4,

        /// <summary>An outline entry.</summary>
        Bookmark = 5,

        /// <summary>A page break.</summary>
        PageBreak = 6,

        /// <summary>A table.</summary>
        Table = 7,

        /// <summary>A table made from records.</summary>
        Records = 8,
    }

    /// <summary>Makes the options of a flow.</summary>
    /// <returns>The options.</returns>
    internal PdfFlowOptions MakeOptions() => new(_font)
    {
        PageWidth = Extent(PageWidths),
        PageHeight = Extent(PageHeights),
        Margin = Extent(Margins),
        BodySize = Extent(Sizes),
        LineSpacing = Extent(Spacings),
        HeadingFont = _choices.Flag() ? _other : null,
        HeadingColor = _choices.Uncommon() ? Color() : null,
        BodyColor = Color(),
        BodyAlignment = Alignment(),
        HeadingAlignment = Alignment(),
        FallbackFonts = _choices.Uncommon() ? [_other] : null,
        PageNumbers = _choices.Flag(),
        PageNumberAlignment = Alignment(),
        PageNumberOffset = _choices.Uncommon() ? Extent(Margins) : null,
        PageNumberPrefix = _choices.Flag() ? "Page " : string.Empty,
        PageNumberSuffix = _choices.Uncommon() ? " of many" : string.Empty,
        Outline = _choices.Flag(),
        PageTemplate = _choices.Flag() ? MakeTemplate() : null,
    };

    /// <summary>Makes the blocks of a flow.</summary>
    /// <returns>The blocks.</returns>
    internal List<PdfFlowBlock> MakeBlocks()
    {
        var count = _choices.Between(1, MaximumBlocks);
        var blocks = new List<PdfFlowBlock>(count);
        for (var i = 0; i < count; i++)
        {
            var block = MakeBlock();
            blocks.Add(_choices.Rare() ? block with { KeepWithNext = true } : block);
            if (block is not PdfFlowHeading heading || !_choices.Rare())
            {
                continue;
            }

            var (level, text) = heading;
            blocks.Add(new PdfFlowBookmark(level, text));
        }

        return blocks;
    }

    /// <summary>Picks a usable number, or now and then one that is not.</summary>
    /// <param name="usual">The usable numbers.</param>
    /// <returns>The number.</returns>
    private float Extent(float[] usual) => _choices.Rare() && _choices.Rare() && _choices.Rare() ? _choices.Pick(Odd) : _choices.Pick(usual);

    /// <summary>Picks a colour.</summary>
    /// <returns>The colour.</returns>
    private PdfRgbColor Color()
    {
        if (_choices.Rare() && _choices.Rare() && _choices.Rare())
        {
            return new(Extent(Odd), 0F, 0F);
        }

        return _choices.Flag() ? PdfRgbColor.Black : PdfRgbColor.FromRgb24((uint)_choices.Next(Colors));
    }

    /// <summary>Picks an alignment.</summary>
    /// <returns>The alignment.</returns>
    private PdfTableAlignment Alignment() => (PdfTableAlignment)_choices.Next((int)PdfTableAlignment.Right + 1);

    /// <summary>Picks text.</summary>
    /// <returns>The text.</returns>
    private string Text() => _choices.Pick(Texts);

    /// <summary>Makes a label on one line, or now and then one that is not.</summary>
    /// <returns>The badge.</returns>
    private PdfFlowBadge MakeBadge() => new(_choices.Rare() ? Text() : "New", Color())
    {
        Color = Color(),
        Font = _choices.Uncommon() ? _other : null,
        FontSize = _choices.Uncommon() ? _choices.Pick(_choices.Uncommon() ? Odd : Sizes) : null,
    };

    /// <summary>Makes a table from records, some with no value to show.</summary>
    /// <returns>The table.</returns>
    private PdfFlowTable MakeRecords()
    {
        var records = new int[_choices.Next(Levels)];
        for (var i = 0; i < records.Length; i++)
        {
            records[i] = _choices.Next(Levels);
        }

        return PdfFlowTable.FromRecords(
            records,
            [PdfTableColumn<int>.Formatted("Value", static record => int.IsEvenInteger(record) ? (IFormattable)record : null, "N0")],
            CancellationToken.None);
    }

    /// <summary>Makes a heading.</summary>
    /// <returns>The heading.</returns>
    private PdfFlowHeading MakeHeading() => new(_choices.Between(1, Levels), Text())
    {
        OutlineTitle = _choices.Uncommon() ? "Outline title" : null,
        InOutline = !_choices.Rare(),
        Color = _choices.Uncommon() ? Color() : null,
        Background = _choices.Uncommon() ? Color() : null,
        Badge = _choices.Uncommon() ? MakeBadge() : null,
    };

    /// <summary>Makes a picture block.</summary>
    /// <returns>The block.</returns>
    private PdfFlowImage MakeImage() => new(_image, _choices.Flag() ? "A picture" : string.Empty, _choices.Flag() ? 0F : Extent(Extents))
    {
        Fit = (PdfFlowImageFit)_choices.Next((int)PdfFlowImageFit.ClipOverflow + 1),
        Alignment = Alignment(),
    };

    /// <summary>Makes a code block.</summary>
    /// <returns>The block.</returns>
    private PdfFlowCodeBlock MakeCode() => new(_choices.Flag() ? "var x = 1;\n\treturn x;\r\n\n    // a comment that is long enough to need wrapping on a narrow page" : Text())
    {
        Font = _choices.Uncommon() ? _other : null,
        FontSize = Extent(Sizes),
        LineSpacing = Extent(Spacings),
        Padding = _choices.Flag() ? 0F : Extent(Margins),
        Indent = _choices.Uncommon() ? Extent(Extents) : 0F,
        TabSpaces = _choices.Next(Levels),
        TextColor = Color(),
        BackgroundColor = _choices.Flag() ? Color() : null,
        Border = _choices.Flag() ? MakeStroke() : null,
        Overflow = (PdfCodeOverflow)_choices.Next((int)PdfCodeOverflow.Clip + 1),
    };

    /// <summary>Makes a pen.</summary>
    /// <returns>The pen.</returns>
    private PdfStroke MakeStroke() => PdfStroke.Black(Extent(Spacings));

    /// <summary>Makes a rule.</summary>
    /// <returns>The rule.</returns>
    private PdfFlowRule MakeRule() => new()
    {
        Thickness = Extent(Spacings),
        Color = Color(),
        Width = _choices.Uncommon() ? Extent(Extents) : null,
        Alignment = Alignment(),
        SpaceBefore = _choices.Uncommon() ? Extent(Margins) : null,
        SpaceAfter = _choices.Uncommon() ? Extent(Margins) : null,
    };

    /// <summary>Makes a block of any kind.</summary>
    /// <returns>The block.</returns>
    private PdfFlowBlock MakeBlock()
    {
        var kind = (BlockKind)_choices.Next((int)BlockKind.Records + 1);
        return kind switch
        {
            BlockKind.Heading => MakeHeading(),
            BlockKind.Image => MakeImage(),
            BlockKind.Code => MakeCode(),
            BlockKind.Rule => MakeRule(),
            BlockKind.Bookmark => new PdfFlowBookmark(_choices.Between(1, Levels), _choices.Flag() ? "Mark" : Text()),
            BlockKind.PageBreak => new PdfFlowPageBreak(),
            BlockKind.Table => MakeTable(),
            BlockKind.Records => MakeRecords(),
            _ => new PdfFlowParagraph(Text()),
        };
    }
}
