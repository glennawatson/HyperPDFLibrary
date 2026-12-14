// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the small values of document creation: colours, pictures, tag descriptions, fonts, columns and rules.</summary>
public sealed class CreationValueFuzzTests
{
    /// <summary>The number of values to check.</summary>
    private const int Samples = 500;

    /// <summary>The number of documents to make.</summary>
    private const int Documents = 60;

    /// <summary>The largest side of a picture.</summary>
    private const int LargestSide = 40;

    /// <summary>The most columns of a wide table, well past those sized on the stack.</summary>
    private const int MostColumns = 100;

    /// <summary>The most fonts of a document.</summary>
    private const int MostFonts = 4;

    /// <summary>The fewest body rows, more than one page holds.</summary>
    private const int FewestRows = 100;

    /// <summary>The most body rows.</summary>
    private const int MostRows = 150;

    /// <summary>The fewest columns a spanning cell covers.</summary>
    private const int LeastSpan = 2;

    /// <summary>The fewest lines of a cell that does not fit the first page of its rows.</summary>
    private const int FewestLines = 60;

    /// <summary>The most lines of such a cell.</summary>
    private const int MostLines = 85;

    /// <summary>The least height of a row taller than the page.</summary>
    private const float ShortestTallRow = 800F;

    /// <summary>The greatest height of such a row.</summary>
    private const float TallestTallRow = 900F;

    /// <summary>The most characters of a cluster.</summary>
    private const int LongestCluster = 4;

    /// <summary>The most two ratios may differ.</summary>
    private const float Close = 1e-6F;

    /// <summary>An ordinary spacing.</summary>
    private const float Spacing = 6F;

    /// <summary>Characters a bundled face may or may not have.</summary>
    private const string Characters = "A0 .é́‍中️\u0001Δ";

    /// <summary>Text sizes, ordinary and ones that would make a row without end.</summary>
    private static readonly float[] FontSizes = [10F, 200F, float.NaN, float.PositiveInfinity, float.MaxValue];

    /// <summary>Numbers inside and outside the ranges a watermark's opacity and a band's size take.</summary>
    private static readonly float[] Opacities = [float.NaN, float.PositiveInfinity, -1F, 0F, 0.5F, 2F];

    /// <summary>A colour made from a text colour has its channels, and a picture's shape is its height over its width.</summary>
    [Test]
    public void ColoursAndPicturesKeepTheirNumbers() =>
        Gen.Select(Gen.Single[0F, 1F], Gen.Single[0F, 1F], Gen.Single[0F, 1F], Gen.Int[0, LargestSide], Gen.Int[0, LargestSide]).Sample(
            static (red, green, blue, width, height) =>
            {
                var colour = PdfCanvasColor.FromRgb(new(red, green, blue));
                var image = new PdfCreatedImage(default, width, height);
                return colour.Equals(PdfCanvasColor.Rgb(red, green, blue))
                    && Math.Abs(image.AspectRatio - (width == 0 ? 0F : (float)height / width)) < Close;
            },
            iter: Samples);

    /// <summary>A tag description deconstructs to what it was made with.</summary>
    [Test]
    public void TagDescriptionsDeconstructToTheirValues() =>
        Gen.Select(Gen.String, Gen.Int[0, byte.MaxValue], Gen.Int[0, byte.MaxValue], Gen.Int[0, (int)PdfListNumbering.Ordered], Gen.Bool).Sample(
            static (text, rows, columns, numbering, listed) =>
            {
                var list = listed ? (PdfListNumbering?)numbering : null;
                var options = new PdfTagOptions(new(text, null, null, text, PdfTableScope.Row, rows, columns, null), list);
                var (alternative, actual, _, title, scope, rowSpan, columnSpan, _, numbered) = options;
                return alternative == text && actual is null && title == text && scope == PdfTableScope.Row && rowSpan == rows
                    && columnSpan == columns && numbered == list;
            },
            iter: Samples);

    /// <summary>A formatted column writes its values with the format and provider given, or the invariant culture.</summary>
    [Test]
    public void FormattedColumnsUseTheirFormat() =>
        Gen.Select(Gen.Int, Gen.OneOf("N0", "X", "D4"), Gen.Bool).Sample(
            static (value, format, provided) =>
            {
                var column = PdfTableColumn<int>.Formatted("Number", static n => n, format, provided ? CultureInfo.InvariantCulture : null);
                var table = PdfFlowTable.FromRecords([value], [column], CancellationToken.None);
                return table.Rows[1].Cells[0].Text == value.ToString(format, CultureInfo.InvariantCulture);
            },
            iter: Samples);

    /// <summary>Fallbacks and the default fallback are added and removed as asked, and fonts agree with their files about clusters.</summary>
    [Test]
    public void FontsKeepTheirFallbacksAndAgreeAboutClusters() =>
        Gen.Select(Gen.Int[0, MostFonts], Gen.Int[0, Characters.Length - 1].Array[0, LongestCluster]).Sample(
            static (fallbacks, picks) =>
            {
                var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
                var source = PdfBundledFonts.OpenOrThrow(PdfBundledFontFamily.Sans, false, false);
                var font = creator.EmbedFont(source);
                var others = Enumerable.Repeat(font, fallbacks).ToArray();
                var listed = font.WithFallbacks((IReadOnlyList<PdfCanvasFont>)others);
                var hosted = listed.WithFallbackHost(creator);
                var cluster = string.Create(picks.Length, picks, static (span, chosen) =>
                {
                    for (var i = 0; i < span.Length; i++)
                    {
                        span[i] = Characters[chosen[i]];
                    }
                });
                var runs = new List<PdfFontFallbackRun>();
                FontFallbackResolver.SplitRuns(hosted, string.Empty, runs);
                var none = runs.Count;
                FontFallbackResolver.SplitRuns(hosted, cluster, runs);
                return listed.Fallbacks.Count == fallbacks
                    && none == 0
                    && (runs.Count == 0) == (cluster.Length == 0)
                    && ReferenceEquals(hosted.WithFallbackHost(creator), hosted)
                    && hosted.WithoutDefaultFallbacks().FallbackHost is null
                    && listed.WithoutDefaultFallbacks().WithoutDefaultFallbacks().FallbackHost is null
                    && FontFallbackResolver.SupportsCluster(font, cluster) == FontFallbackResolver.SupportsCluster(source, cluster)
                    && (hosted.SplitRuns(cluster).Count == 0) == (cluster.Length == 0);
            },
            iter: Documents);

    /// <summary>A PDF/UA claim is kept only when every font the document used is embedded.</summary>
    [Test]
    public void TheAccessibilityClaimNeedsEveryFontEmbedded() =>
        Gen.Select(Gen.Bool.Array[0, MostFonts], Gen.Bool).Sample(
            static (embedded, second) =>
            {
                var creator = new PdfDocumentCreator(new() { Title = "Fuzz", Language = "en", Tagged = true, UaClaim = second ? PdfUaConformance.Part2 : PdfUaConformance.Part1 });
                foreach (var own in embedded)
                {
                    _ = own
                        ? creator.EmbedFont(PdfBundledFonts.OpenOrThrow(PdfBundledFontFamily.Sans, false, false))
                        : creator.AddBuiltInFont(AppearanceFont.Helvetica);
                }

                return creator.Finish().ClaimsPdfUa == Array.TrueForAll(embedded, static own => own);
            },
            iter: Documents);

    /// <summary>A table of many columns is written or refused.</summary>
    [Test]
    public void WideTablesAreWrittenOrRefused() =>
        Gen.Select(Gen.Int[1, MostColumns], Gen.Bool, Gen.Bool).Sample(
            static (columns, fill, sized) =>
            {
                var cells = Enumerable.Range(0, columns).Select(static i => new PdfTableCell(i.ToString(CultureInfo.InvariantCulture))).ToArray();
                var table = new PdfFlowTable([new(cells), new(cells)]) { FillAvailableWidth = fill, ColumnSizing = sized ? [.. Enumerable.Repeat(PdfTableColumnWidth.Auto, columns)] : [] };
                var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
                try
                {
                    return creator.AddFlow([table], CancellationToken.None) > 0;
                }
                catch (ArgumentException)
                {
                    return true;
                }
            },
            iter: Documents);

    /// <summary>A heading followed by a table of rows with a height keeps with it, whether or not the rows have cells.</summary>
    [Test]
    public void TablesOfEmptyRowsAreWritten() =>
        Gen.Select(Gen.Int[1, MostFonts], Gen.Single[1F, LargestSide]).Sample(
            static (rows, height) =>
            {
                var table = new PdfFlowTable([.. Enumerable.Range(0, rows).Select(_ => new PdfTableRow([]) { Height = height })]);
                var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);

                // The heading comes part way down a page, so what follows it is measured to see whether both fit.
                var filled = new PdfFlowTable([.. Enumerable.Range(0, rows).Select(_ => new PdfTableRow([new("cell")]) { Height = height })]);
                var heading = new PdfFlowHeading(1, "Heading");
                return creator.AddFlow([new PdfFlowParagraph("Intro"), heading, table, heading, filled], CancellationToken.None) > 0;
            },
            iter: Documents);

    /// <summary>A code block in a heading row is drawn again on each page the table goes on to.</summary>
    [Test]
    public void RepeatedCodeHeadingsAreWritten() =>
        Gen.Select(Gen.Int[FewestRows, MostRows], Gen.Bool, Gen.Int[1, MostFonts]).Sample(
            static (rows, tagged, lines) =>
            {
                var code = new PdfFlowCodeBlock(string.Join('\n', Enumerable.Repeat("var x = 1;", lines)));
                var body = Enumerable.Range(0, rows).Select(static i => new PdfTableRow([new(i.ToString(CultureInfo.InvariantCulture))]));
                var table = new PdfFlowTable([new([new(code)]), .. body]) { HeaderRows = 1 };
                var creator = new PdfDocumentCreator(new() { Tagged = tagged });
                return creator.AddFlow([table], CancellationToken.None) > 0;
            },
            iter: Documents);

    /// <summary>
    /// Rows whose cells all span columns take their column count from the spans, when the rows are alike, when the last
    /// is wider and when each has one cell.
    /// </summary>
    [Test]
    public void RowsOfSpanningCellsAreWritten() =>
        Gen.Select(Gen.Int[LeastSpan, MostFonts].Array[LeastSpan, MostFonts], Gen.Int[LeastSpan, MostFonts]).Sample(
            static (spans, rows) =>
            {
                var alike = Spanning(spans);
                var single = Spanning(spans.AsSpan(0, 1));
                var wider = new PdfTableRow([.. alike.Cells, new PdfTableCell("more") { ColumnSpan = LeastSpan }]);
                return Writes([.. Enumerable.Repeat(alike, rows)])
                    && Writes([.. Enumerable.Repeat(single, rows)])
                    && Writes([.. Enumerable.Repeat(alike, rows), wider]);
            },
            iter: Documents);

    /// <summary>
    /// A cell spanning a row far taller than the page still has its last lines drawn, on the page after the one the cell
    /// started on.
    /// </summary>
    [Test]
    public void SpanningCellsBesideRowsTallerThanThePageAreWritten() =>
        Gen.Select(Gen.Int[FewestLines, MostLines], Gen.Single[ShortestTallRow, TallestTallRow]).Sample(
            static (lines, height) =>
            {
                var cell = new PdfTableCell(string.Join('\n', Enumerable.Repeat("x", lines))) { RowSpan = LeastSpan };
                var table = new PdfFlowTable([new([cell]) { Height = height }, new([])]) { HeaderRows = 0 };
                var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
                return creator.AddFlow([table], CancellationToken.None) > 1;
            },
            iter: Documents);

    /// <summary>A badge's label is on one line.</summary>
    [Test]
    public void BadgeLabelsAreOnOneLine() =>
        Gen.Select(Gen.OneOf("a", "b", " ").Array[1, LongestCluster], Gen.OneOf("\r", "\n")).Sample(
            static (pieces, broken) =>
            {
                var text = string.Concat(pieces);
                return Accepts(new PdfFlowBadge(text, default).Validate) && !Accepts(new PdfFlowBadge(text + broken, default).Validate);
            },
            iter: Documents);

    /// <summary>A table row of any size of text is written, or refused when it would never end.</summary>
    [Test]
    public void TableRowsOfAnyTextSizeAreWrittenOrRefused() =>
        Gen.Int[1, LongestCluster].Sample(
            static lines =>
            {
                var text = string.Join('\n', Enumerable.Repeat("x", lines));
                return Array.TrueForAll(FontSizes, size => Writes([new([new(text) { FontSize = size }]) { Height = LargestSide }]));
            },
            iter: Documents);

    /// <summary>A watermark is made from text on one line, with numbers that are in range, and is otherwise refused.</summary>
    [Test]
    public void WatermarksAreMadeOrRefused() =>
        Gen.Select(Gen.OneOf("a", "b", " ").Array[1, LongestCluster], Gen.OneOf("\r", "\n")).Sample(
            static (pieces, broken) =>
            {
                var text = string.Concat(pieces);
                return !IsMade(text + broken, 1F) && Array.TrueForAll(Opacities, value => IsMade(text, value) == value is >= 0F and <= 1F);
            },
            iter: Samples);

    /// <summary>Marked content cannot be opened inside marked content.</summary>
    [Test]
    public void MarkedContentDoesNotNest() =>
        Gen.Select(Gen.Bool, Gen.OneOf("P", "Span", "H1")).Sample(
            static (artifact, type) =>
            {
                var creator = new PdfDocumentCreator(new() { Tagged = true });
                var tags = creator.Tags!;
                var element = tags.AddElement(tags.Root, type);
                using var page = creator.BeginPage(LargestSide, LargestSide);
                if (artifact)
                {
                    page.BeginArtifact(PdfArtifactKind.Layout);
                }
                else
                {
                    page.BeginContent(element);
                }

                try
                {
                    page.BeginContent(element);
                    return false;
                }
                catch (InvalidOperationException)
                {
                    return true;
                }
            },
            iter: Documents);

    /// <summary>Document parts over a page whose object was replaced still name the other pages.</summary>
    [Test]
    public void DocumentPartsSkipReplacedPages() =>
        Gen.Select(Gen.Int[LeastSpan, MostFonts], Gen.Int[0, MostFonts]).Sample(
            static (pages, damaged) =>
            {
                var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
                for (var i = 0; i < pages; i++)
                {
                    using var page = creator.BeginPage(LargestSide, LargestSide);
                    _ = page.Finish();
                }

                creator.Builder.Set(creator.Builder.GetPageId(damaged % pages), PdfValue.FromInteger(0));

                creator.SetDocumentParts(new(PdfDocumentPartItem.Leaf(0, pages - 1)));
                return creator.ToArray().Length > 0;
            },
            iter: Documents);

    /// <summary>A rectangle filled with a pattern and a shading is written.</summary>
    [Test]
    public void PatternFillsAreWritten() =>
        Gen.Single[1F, LargestSide].Sample(
            static side =>
            {
                var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
                var pattern = PdfPatternWriter.AddTilingPattern(creator.Sink, new(0F, 0F, side, side), side, side, "0 0 1 1 re f\n"u8, new(creator.Sink), []);
                var shading = PdfShadingWriter.AddAxial(creator.Sink, new(0F, 0F), new(side, side), [new(0F, 0F, 0F, 0F), new(1F, 1F, 1F, 1F)], true, false);
                using var page = creator.BeginPage(LargestSide, LargestSide);
                page.FillRectangleWithPattern(pattern, 0F, 0F, side, side);
                page.FillRectangleWithShading(shading, 0F, 0F, side, side);
                _ = page.Finish();
                return creator.ToArray().Length > 0;
            },
            iter: Documents);

    /// <summary>A page background's band needs a finite size that is not negative, and a page band a positive height.</summary>
    [Test]
    public void BandsAreAcceptedOrRefused() =>
        Gen.Enum<PdfPageEdge>().Sample(
            static edge => Array.TrueForAll(
                Opacities,
                size => Accepts(new PdfPageBackground { Bands = [new(edge, size, default)] }.Validate) == (float.IsFinite(size) && size >= 0F)
                    && Accepts((PdfPageBand.Of() with { Height = size }).Validate) == (float.IsFinite(size) && size > 0F)),
            iter: Documents);

    /// <summary>A rule's spacing must be a finite number that is not negative.</summary>
    [Test]
    public void RuleSpacingIsCheckedForItsValue() =>
        Gen.Select(Gen.OneOf(0F, Spacing, -1F, float.NaN, float.PositiveInfinity, float.NegativeInfinity), Gen.Bool).Sample(
            static (space, before) =>
            {
                var rule = before ? new PdfFlowRule { SpaceBefore = space } : new PdfFlowRule { SpaceAfter = space };
                var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
                try
                {
                    _ = creator.AddFlow([rule], CancellationToken.None);
                    return float.IsFinite(space) && space >= 0F;
                }
                catch (ArgumentOutOfRangeException)
                {
                    return !float.IsFinite(space) || space < 0F;
                }
            },
            iter: Samples);

    /// <summary>Makes a row of cells with the given spans.</summary>
    /// <param name="spans">The columns each cell covers.</param>
    /// <returns>The row.</returns>
    private static PdfTableRow Spanning(ReadOnlySpan<int> spans) => new([.. spans.ToArray().Select(static span => new PdfTableCell("cell") { ColumnSpan = span })]);

    /// <summary>Writes a table of some rows.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns><see langword="true"/> when it is written, or refused for a span wider than the table.</returns>
    private static bool Writes(PdfTableRow[] rows)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        try
        {
            return creator.AddFlow([new PdfFlowTable(rows)], CancellationToken.None) > 0;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    /// <summary>Checks a value that refuses numbers out of range.</summary>
    /// <param name="validate">The check.</param>
    /// <returns><see langword="true"/> when nothing is refused.</returns>
    private static bool Accepts(Action validate)
    {
        try
        {
            validate();
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Makes a watermark from text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="opacity">How opaque it is.</param>
    /// <returns><see langword="true"/> when nothing is refused.</returns>
    private static bool IsMade(string text, float opacity)
    {
        try
        {
            (PdfWatermark.FromText(text) with { Opacity = opacity }).Validate();
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
