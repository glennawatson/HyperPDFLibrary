// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Lays out generated rich tables with spans, mixed content and page breaks.</summary>
public sealed class RichTableFuzzTests
{
    /// <summary>The number of generated tables.</summary>
    private const int Samples = 400;

    /// <summary>The most columns in a table.</summary>
    private const int MostColumns = 4;

    /// <summary>A line spacing that makes lines too short to measure.</summary>
    private const float TinySpacing = 0.0001F;

    /// <summary>The description of the test image.</summary>
    private const string Description = "A square";

    /// <summary>A column count past the stack allocated layout.</summary>
    private const int ManyColumns = 24;

    /// <summary>The most rows in a table.</summary>
    private const int MostRows = 7;

    /// <summary>The narrowest generated page.</summary>
    private const int NarrowPage = 90;

    /// <summary>The widest generated page.</summary>
    private const int WidePage = 420;

    /// <summary>The page margin.</summary>
    private const int Margin = 8;

    /// <summary>The side of the test image in pixels.</summary>
    private const int ImageSide = 40;

    /// <summary>The most words or code lines in a cell.</summary>
    private const int MostWords = 30;

    /// <summary>The smallest generated font size.</summary>
    private const int SmallestFont = 4;

    /// <summary>The largest generated font size.</summary>
    private const int LargestFont = 30;

    /// <summary>The most header rows.</summary>
    private const int MostHeaderRows = 3;

    /// <summary>The largest generated small measure, such as padding.</summary>
    private const int LargestSmall = 6;

    /// <summary>The words used in cell text, including one too long for a narrow column.</summary>
    private static readonly string[] Words = ["a", "table", "cell", "with", "several", "words", "incomprehensibilities0123456789", string.Empty, "line\nbreak", "cr\r\nlf", "  spaced  ", "old\rmac"];

    /// <summary>What a cell holds.</summary>
    private enum Content
    {
        /// <summary>Plain text.</summary>
        Plain = 0,

        /// <summary>Styled runs.</summary>
        Runs = 1,

        /// <summary>An image alone.</summary>
        Picture = 2,

        /// <summary>An image and text.</summary>
        PictureAndText = 3,

        /// <summary>A code block.</summary>
        Code = 4,

        /// <summary>A paragraph, a rule, a heading and an image.</summary>
        Mixed = 5,

        /// <summary>Code around an empty paragraph.</summary>
        Listings = 6,

        /// <summary>Rules around a page break.</summary>
        Rules = 7,

        /// <summary>No content.</summary>
        Nothing = 8,

        /// <summary>Text with explicit line ends.</summary>
        Lines = 9,

        /// <summary>One word far wider than a column.</summary>
        LongWord = 10,
    }

    /// <summary>Choices that are either on or off.</summary>
    [Flags]
    private enum Choices
    {
        /// <summary>No choice.</summary>
        None = 0,

        /// <summary>The first choice.</summary>
        First = 1 << 0,

        /// <summary>The second choice.</summary>
        Second = 1 << 1,

        /// <summary>The third choice.</summary>
        Third = 1 << 2,

        /// <summary>The fourth choice.</summary>
        Fourth = 1 << 3,

        /// <summary>The fifth choice.</summary>
        Fifth = 1 << 4,

        /// <summary>The sixth choice.</summary>
        Sixth = 1 << 5,

        /// <summary>The seventh choice.</summary>
        Seventh = 1 << 6,

        /// <summary>Every choice.</summary>
        All = First | Second | Third | Fourth | Fifth | Sixth | Seventh,
    }

    /// <summary>Every table is written to a readable document, or refused because its spans do not fit.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    [Test]
    public void GeneratedTablesAreLaidOutOrRefused(CancellationToken cancellationToken)
    {
        var choices = Gen.Int[0, (int)Choices.All].Select(static bits => (Choices)bits);
        var look = Gen.Select(
            choices,
            Gen.Int[SmallestFont, LargestFont],
            Gen.Enum<PdfTableAlignment>(),
            Gen.Int[0, LargestSmall],
            static (on, size, alignment, small) => new Look(on, size, alignment, small));
        var span = Gen.Frequency((MostColumns, Gen.Const(1)), (1, Gen.Int[1, MostColumns]));
        var cell = Gen.Select(Gen.Enum<Content>(), Gen.Int[0, MostWords], look, span, span, static (content, words, style, across, down) => new CellShape(content, words, style, across, down));
        var page = Gen.Select(Gen.Int[NarrowPage, WidePage], Gen.Int[NarrowPage, WidePage], static (width, height) => new PageShape(width, height));
        var columns = Gen.Frequency((MostColumns, Gen.Int[1, MostColumns]), (1, Gen.Int[MostColumns, ManyColumns]));
        var rows = columns.SelectMany(count => cell.Array[count].Array[0, MostRows]);
        var variants = Gen.Int[0, (int)Choices.All].Select(static bits => (Choices)bits);
        var height = Gen.Frequency((MostRows, Gen.Const(0F)), (1, Gen.OneOf(Gen.Const(float.NaN), Gen.Int[1, NarrowPage].Select(static points => (float)points))));
        var extras = Gen.Select(variants, height);
        var table = Gen.Select(
            rows,
            look,
            Gen.Int[0, MostHeaderRows],
            page,
            extras,
            static (cells, style, headers, size, extra) => new TableShape(cells, style, headers, size, extra.Item1, extra.Item2));
        table.Sample(shape => Lays(shape, cancellationToken), iter: Samples);
    }

    /// <summary>Zero line spacing, very many columns, a long split listing and padding taller than the page are all laid out.</summary>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task ExtremeTablesAreLaidOut(CancellationToken cancellationToken)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var font = creator.EmbedFont(CreationTestKit.OpenFont());
        var image = creator.AddRaster(new(PdfRasterFormat.Gray8, ImageSide, ImageSide, new byte[ImageSide * ImageSide]), PdfImageOptions.Default, cancellationToken);
        var options = new PdfFlowOptions(font) { PageWidth = WidePage, PageHeight = NarrowPage, Margin = Margin };
        var flat = new PdfFlowTable([new([PdfTableCell.FromRuns(new PdfTextRun("flat"))])]) { CellPadding = 0 };
        var wide = new PdfFlowTable([PdfTableRow.FromText([.. Enumerable.Repeat("x", ManyColumns * MostColumns)])]);
        var listing = new PdfFlowTable([new([new PdfTableCell(new PdfFlowCodeBlock(Code(MostWords)) { Padding = LargestSmall })])]);
        PdfFlowImage[] pictures = [new(image, Description) { Fit = PdfFlowImageFit.ClipOverflow }, new(image, Description) { Fit = PdfFlowImageFit.ScaleToWidth }];
        var padded = new PdfFlowTable([new([new PdfTableCell(pictures[0]), new PdfTableCell(pictures[1])])]) { CellPadding = NarrowPage };

        var flatPages = PdfTextFlow.Add(creator, [flat], options with { LineSpacing = TinySpacing }, cancellationToken);
        var empty = new PdfFlowTable([new([]) { Height = Margin }]);
        var pages = PdfTextFlow.Add(creator, [wide, listing, padded, new PdfFlowParagraph("Then") { KeepWithNext = true }, empty], options, cancellationToken);

        var tagged = new PdfDocumentCreator(new() { Title = "Tables", Language = "en", Tagged = true });
        var taggedFont = tagged.EmbedFont(CreationTestKit.OpenFont());
        var repeated = new PdfFlowTable(
        [
            new([new PdfTableCell(new PdfFlowCodeBlock(Code(1)))]),
            .. Enumerable.Range(0, MostWords).Select(static _ => new PdfTableRow([PdfTableCell.FromRuns(new PdfTextRun("body"))])),
        ]);
        var repeatedPages = PdfTextFlow.Add(tagged, [repeated], options with { BodyFont = taggedFont }, cancellationToken);

        await Assert.That(flatPages).IsGreaterThan(0);
        await Assert.That(pages).IsGreaterThan(1);
        await Assert.That(repeatedPages).IsGreaterThan(1);
    }

    /// <summary>Determines whether a switch is on.</summary>
    /// <param name="look">The choices.</param>
    /// <param name="choice">The switch.</param>
    /// <returns><see langword="true"/> when on.</returns>
    private static bool Has(Look look, Choices choice) => (look.On & choice) != 0;

    /// <summary>Lays out one generated table.</summary>
    /// <param name="shape">The table.</param>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns><see langword="true"/> when the result is acceptable.</returns>
    private static bool Lays(TableShape shape, CancellationToken cancellationToken)
    {
        var creator = new PdfDocumentCreator(Has(shape.Look, Choices.First) ? new() { Title = "Tables", Language = "en", Tagged = true } : PdfDocumentCreatorOptions.Default);
        var font = creator.EmbedFont(CreationTestKit.OpenFont());
        var image = creator.AddRaster(new(PdfRasterFormat.Gray8, ImageSide, ImageSide, new byte[ImageSide * ImageSide]), PdfImageOptions.Default, cancellationToken);
        var options = new PdfFlowOptions(font)
        {
            PageWidth = shape.Page.Width,
            PageHeight = shape.Page.Height,
            Margin = Margin,
            LineSpacing = shape.Look.Small == 0 ? TinySpacing : 1,
            HeadingFont = Has(shape.Look, Choices.Sixth) ? font : null,
        };
        try
        {
            var before = new PdfFlowParagraph("Before") { KeepWithNext = (shape.Variant & Choices.Third) != 0 };
            var pages = PdfTextFlow.Add(creator, [new PdfFlowParagraph("Intro"), before, Table(shape, font, image), new PdfFlowParagraph("After")], options, cancellationToken);
            using var reopened = PdfDocumentReader.Open(creator.ToArray(), null);
            return pages > 0 && reopened.PageCount == pages;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    /// <summary>Makes the table a shape describes.</summary>
    /// <param name="shape">The table.</param>
    /// <param name="font">The document's font.</param>
    /// <param name="image">The document's image.</param>
    /// <returns>The rows with their spans, styled.</returns>
    private static PdfFlowTable Table(TableShape shape, PdfCanvasFont font, PdfCreatedImage image)
    {
        var columns = shape.Cells.Length == 0 ? 0 : shape.Cells[0].Length;
        var rows = new PdfTableRow[shape.Cells.Length];
        var covered = new int[columns];
        for (var r = 0; r < rows.Length; r++)
        {
            rows[r] = new(Row(shape, r, covered, font, image)) { Height = shape.RowHeight > 0 || float.IsNaN(shape.RowHeight) ? shape.RowHeight : null };
        }

        if ((shape.Variant & (Choices.Second | Choices.Sixth)) == (Choices.Second | Choices.Sixth))
        {
            rows = Array.ConvertAll(rows, static row => row with { Cells = [] });
        }

        return Styled(new(rows) { HeaderRows = shape.Headers }, shape.Look, columns, font);
    }

    /// <summary>Makes one row's cells, skipping columns covered from above.</summary>
    /// <param name="shape">The table.</param>
    /// <param name="row">The row.</param>
    /// <param name="covered">The first free row of each column, updated for this row's spans.</param>
    /// <param name="font">The document's font.</param>
    /// <param name="image">The document's image.</param>
    /// <returns>The cells.</returns>
    private static List<PdfTableCell> Row(TableShape shape, int row, int[] covered, PdfCanvasFont font, PdfCreatedImage image)
    {
        var cells = new List<PdfTableCell>();
        for (var column = 0; column < covered.Length;)
        {
            if (covered[column] > row)
            {
                column++;
                continue;
            }

            var drawn = shape.Cells[row][column];
            var plain = (shape.Variant & Choices.First) != 0;
            var across = plain ? 1 : Fit(drawn.Across, covered.Length - column, covered, column, row);
            var down = plain ? 1 : Math.Min(drawn.Down, shape.Cells.Length - row);
            cells.Add(Spanned(shape.Variant, drawn, across, down, font, image));
            covered.AsSpan(column, across).Fill(row + down);
            column += across;
        }

        // Some plain tables are ragged: every other row is a cell short.
        if ((shape.Variant & (Choices.First | Choices.Seventh)) == (Choices.First | Choices.Seventh) && !int.IsEvenInteger(row))
        {
            cells.RemoveAt(cells.Count - 1);
        }

        return cells;
    }

    /// <summary>Makes one cell with its span: plain text, or styled with a fitted or an unchecked span.</summary>
    /// <param name="variant">The table's variations.</param>
    /// <param name="drawn">The cell choices.</param>
    /// <param name="across">The fitted column span.</param>
    /// <param name="down">The fitted row span.</param>
    /// <param name="font">The document's font.</param>
    /// <param name="image">The document's image.</param>
    /// <returns>The cell.</returns>
    private static PdfTableCell Spanned(Choices variant, CellShape drawn, int across, int down, PdfCanvasFont font, PdfCreatedImage image)
    {
        if ((variant & Choices.First) != 0)
        {
            return Coloured(new(Text(drawn.Words, drawn.Look.Small)), drawn.Look, font);
        }

        var unclamped = (variant & (Choices.Fourth | Choices.Fifth)) == (Choices.Fourth | Choices.Fifth);
        return Cell(drawn, font, image) with { ColumnSpan = unclamped ? drawn.Across : across, RowSpan = unclamped ? drawn.Down : down };
    }

    /// <summary>Gets a column span that stays inside the table and clear of spans from above.</summary>
    /// <param name="wanted">The span drawn.</param>
    /// <param name="room">The columns left.</param>
    /// <param name="covered">The first free row of each column.</param>
    /// <param name="column">The starting column.</param>
    /// <param name="row">The row.</param>
    /// <returns>The span.</returns>
    private static int Fit(int wanted, int room, int[] covered, int column, int row)
    {
        var span = 1;
        while (span < Math.Min(wanted, room) && covered[column + span] <= row)
        {
            span++;
        }

        return span;
    }

    /// <summary>Applies the table-wide settings a shape chooses.</summary>
    /// <param name="table">The table.</param>
    /// <param name="look">The choices.</param>
    /// <param name="columns">The column count.</param>
    /// <param name="font">The document's font.</param>
    /// <returns>The styled table.</returns>
    private static PdfFlowTable Styled(PdfFlowTable table, Look look, int columns, PdfCanvasFont font) =>
        Sized(table, look, columns) with
        {
            FillAvailableWidth = Has(look, Choices.Fourth),
            ColumnAlignments = Has(look, Choices.Fifth) ? [PdfTableAlignment.Right, look.Alignment] : [],
            CellPadding = look.Small == LargestSmall && Has(look, Choices.First) ? NarrowPage : look.Small,
            FontSize = Has(look, Choices.Fifth) ? look.Size : null,
            Border = Has(look, Choices.Sixth) ? null : PdfStroke.Black(1),
            BorderMode = Has(look, Choices.Seventh) ? PdfTableBorderMode.Horizontal : PdfTableBorderMode.Grid,
            BodyFont = Has(look, Choices.First) ? font : null,
            HeaderFont = Has(look, Choices.Second) ? font : null,
        };

    /// <summary>Gives the columns mixed sizing, fixed widths or neither.</summary>
    /// <param name="table">The table.</param>
    /// <param name="look">The choices.</param>
    /// <param name="columns">The column count.</param>
    /// <returns>The sized table.</returns>
    private static PdfFlowTable Sized(PdfFlowTable table, Look look, int columns)
    {
        if (Has(look, Choices.Second))
        {
            PdfTableColumnWidth[] kinds = [PdfTableColumnWidth.Auto, PdfTableColumnWidth.Fixed(ImageSide), PdfTableColumnWidth.Proportional(look.Size)];
            return table with { ColumnSizing = [.. Enumerable.Range(0, columns).Select(column => kinds[(column + look.Small) % kinds.Length])] };
        }

        return Has(look, Choices.Third) ? table with { ColumnWidths = [.. Enumerable.Repeat((float)ImageSide, columns)] } : table;
    }

    /// <summary>Makes one styled cell.</summary>
    /// <param name="shape">The choices.</param>
    /// <param name="font">The document's font.</param>
    /// <param name="image">The document's image.</param>
    /// <returns>The cell.</returns>
    private static PdfTableCell Cell(CellShape shape, PdfCanvasFont font, PdfCreatedImage image) =>
        Coloured(Body(shape, font, image), shape.Look, font) with { FontSize = Has(shape.Look, Choices.First) ? shape.Look.Size : null };

    /// <summary>Gives a cell the colours, alignment and font that do not need the rich layout.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="look">The choices.</param>
    /// <param name="font">The document's font.</param>
    /// <returns>The styled cell.</returns>
    private static PdfTableCell Coloured(PdfTableCell cell, Look look, PdfCanvasFont font) =>
        cell with
        {
            BackgroundColor = Has(look, Choices.Second) ? PdfRgbColor.White : null,
            TextColor = Has(look, Choices.Third) ? PdfRgbColor.Black : null,
            Alignment = Has(look, Choices.Fourth) ? look.Alignment : null,
            Font = Has(look, Choices.Fifth) ? font : null,
        };

    /// <summary>Makes a cell holding the chosen content.</summary>
    /// <param name="shape">The choices.</param>
    /// <param name="font">The document's font.</param>
    /// <param name="image">The document's image.</param>
    /// <returns>The cell.</returns>
    private static PdfTableCell Body(CellShape shape, PdfCanvasFont font, PdfCreatedImage image)
    {
        var look = shape.Look;
        var text = Text(shape.Words, look.Small);
        return shape.Content switch
        {
            Content.Plain => new(text),
            Content.Runs => new(Runs(shape, font)),
            Content.Picture => new(Picture(shape, image)),
            Content.PictureAndText => new(Picture(shape, image), text),
            Content.Code => new(Listing(shape)),
            Content.Mixed => new([new PdfFlowParagraph(text), Rule(shape), new PdfFlowHeading(Math.Max(1, look.Small), "Heading"), Picture(shape, image)]),
            Content.Listings => new([Listing(shape), new PdfFlowParagraph(string.Empty), Listing(shape)]),
            Content.Rules => new([Rule(shape), new PdfFlowPageBreak(), Rule(shape)]),
            Content.Lines => new([new PdfTextRun($"{text}\r\n{Text(look.Small, shape.Words)}\n\r ")]),
            Content.LongWord => new([new PdfTextRun(string.Concat(Enumerable.Repeat(Words[look.Small], Math.Max(1, shape.Words))))]),
            _ => new(string.Empty),
        };
    }

    /// <summary>Makes three runs of different styles, the last empty.</summary>
    /// <param name="shape">The choices.</param>
    /// <param name="font">The document's font.</param>
    /// <returns>The runs.</returns>
    private static PdfTextRun[] Runs(CellShape shape, PdfCanvasFont font) =>
    [
        new PdfTextRun(Text(shape.Words, shape.Look.Small)) { FontSize = shape.Look.Size },
        new PdfTextRun(Text(shape.Look.Small, shape.Words)) { Color = PdfRgbColor.White, Font = font },
        new PdfTextRun(string.Empty),
    ];

    /// <summary>Makes an image block.</summary>
    /// <param name="shape">The choices.</param>
    /// <param name="image">The document's image.</param>
    /// <returns>The block.</returns>
    private static PdfFlowImage Picture(CellShape shape, PdfCreatedImage image) =>
        new(image, Has(shape.Look, Choices.First) ? Description : string.Empty, shape.Words * shape.Look.Small) { Fit = (PdfFlowImageFit)(shape.Words % Enum.GetValues<PdfFlowImageFit>().Length) };

    /// <summary>Makes a code block.</summary>
    /// <param name="shape">The choices.</param>
    /// <returns>The block.</returns>
    private static PdfFlowCodeBlock Listing(CellShape shape) =>
        new(Code(shape.Words))
        {
            Overflow = (PdfCodeOverflow)(shape.Look.Small % Enum.GetValues<PdfCodeOverflow>().Length),
            FontSize = shape.Look.Size,
            Indent = shape.Look.Small,
            Padding = shape.Look.Small,
            BackgroundColor = Has(shape.Look, Choices.Second) ? PdfRgbColor.White : null,
            Border = Has(shape.Look, Choices.Third) ? PdfStroke.Black(1) : null,
        };

    /// <summary>Makes a rule block.</summary>
    /// <param name="shape">The choices.</param>
    /// <returns>The block.</returns>
    private static PdfFlowRule Rule(CellShape shape) =>
        new()
        {
            Width = Has(shape.Look, Choices.Fourth) ? shape.Words * shape.Look.Size : null,
            Alignment = shape.Look.Alignment,
            Thickness = 1 + shape.Look.Small,
            SpaceBefore = Has(shape.Look, Choices.Fifth) ? shape.Look.Small : null,
            SpaceAfter = Has(shape.Look, Choices.Sixth) ? shape.Look.Small : null,
        };

    /// <summary>Makes text of a chosen length.</summary>
    /// <param name="count">The word count.</param>
    /// <param name="start">The first word.</param>
    /// <returns>The text.</returns>
    private static string Text(int count, int start) => string.Join(' ', Enumerable.Range(start, count).Select(static index => Words[index % Words.Length]));

    /// <summary>Makes code of a chosen number of lines.</summary>
    /// <param name="count">The line count.</param>
    /// <returns>The code.</returns>
    private static string Code(int count) => string.Join('\n', Enumerable.Range(0, count).Select(CodeLine));

    /// <summary>Makes one line of code; every other line is blank.</summary>
    /// <param name="index">The line number.</param>
    /// <returns>The line.</returns>
    private static string CodeLine(int index) => int.IsEvenInteger(index) ? string.Empty : $"\tif (value{index} > 0) return value{index};";

    /// <summary>Choices about how something looks.</summary>
    /// <param name="On">The switches.</param>
    /// <param name="Size">A font size or weight.</param>
    /// <param name="Alignment">An alignment.</param>
    /// <param name="Small">A small measure.</param>
    private sealed record Look(Choices On, int Size, PdfTableAlignment Alignment, int Small);

    /// <summary>The choices for one cell.</summary>
    /// <param name="Content">What it holds.</param>
    /// <param name="Words">How much it holds.</param>
    /// <param name="Look">How it looks.</param>
    /// <param name="Across">The columns it asks for.</param>
    /// <param name="Down">The rows it asks for.</param>
    private sealed record CellShape(Content Content, int Words, Look Look, int Across, int Down);

    /// <summary>The page size.</summary>
    /// <param name="Width">The width.</param>
    /// <param name="Height">The height.</param>
    private sealed record PageShape(int Width, int Height);

    /// <summary>The choices for one table.</summary>
    /// <param name="Cells">The cell choices by row.</param>
    /// <param name="Look">The table's look.</param>
    /// <param name="Headers">The header rows.</param>
    /// <param name="Page">The page size.</param>
    /// <param name="Variant">Plain cells, a heading before, spans left unclamped or empty rows.</param>
    /// <param name="RowHeight">An explicit row height, zero for none.</param>
    private sealed record TableShape(CellShape[][] Cells, Look Look, int Headers, PageShape Page, Choices Variant, float RowHeight);
}
