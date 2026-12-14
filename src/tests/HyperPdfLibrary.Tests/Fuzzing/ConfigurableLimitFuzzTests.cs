// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Composition;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Each limit on hostile input is a default that the options can move either way.</summary>
public sealed class ConfigurableLimitFuzzTests
{
    /// <summary>The widest table generated.</summary>
    private const int MaximumColumns = 1200;

    /// <summary>The widest tab generated, past the default limit.</summary>
    private const int MaximumTabs = 600;

    /// <summary>The widest span written into a document.</summary>
    private const int MaximumSpan = 24;

    /// <summary>The samples of a property that writes a document.</summary>
    private const int Documents = 24;

    /// <summary>A row height of many pages.</summary>
    private const float TallRow = 40_000F;

    /// <summary>Fewer pages than the tall row needs.</summary>
    private const int FewPages = 8;

    /// <summary>More pages than the tall row needs.</summary>
    private const int ManyPages = 500;

    /// <summary>Fewer marks than the leader's tab holds.</summary>
    private const int FewMarks = 8;

    /// <summary>Where the leader's tab stop is.</summary>
    private const float LeaderStop = 150F;

    /// <summary>The page height of the leader document.</summary>
    private const float PageHeight = 200F;

    /// <summary>The most rows and repeats generated.</summary>
    private const int FewRows = 6;

    /// <summary>The columns of the short-row table.</summary>
    private const int FilledColumns = 4;

    /// <summary>A Markdown table is a table while its columns are within the options' limit, below or above the default.</summary>
    [Test]
    public void MarkdownColumnLimitFollowsOptions() =>
        Gen.Select(Gen.Int[2, MaximumColumns], Gen.Int[2, MaximumColumns]).Sample(static (columns, limit) =>
        {
            var header = string.Join('|', Enumerable.Repeat("a", columns));
            var rule = string.Join('|', Enumerable.Repeat("-", columns));
            var result = PdfMarkdown.Convert($"{header}\n{rule}\n{header}", new() { MaximumTableColumns = limit }, CancellationToken.None);
            return result.Blocks.Any(static block => block is PdfGrid) == columns <= limit;
        });

    /// <summary>A table read from a file has at most the columns the options allow.</summary>
    [Test]
    public void ReadColumnLimitFollowsOptions() =>
        Gen.Select(Gen.Int[1, MaximumColumns], Gen.Int[1, MaximumColumns]).Sample(static (span, limit) =>
        {
            var table = new PdfSemanticNode(PdfSemanticRole.Table, PdfNodeOrigin.Tagged, 0);
            var row = new PdfSemanticNode(PdfSemanticRole.TableRow, PdfNodeOrigin.Tagged, 0);
            row.Add(new(PdfSemanticRole.TableCell, PdfNodeOrigin.Tagged, 0) { ColumnSpan = span });
            table.Add(row);
            var options = new PdfTableReadOptions { MaximumColumns = limit };
            var builder = new LogicalTableBuilder(options);
            builder.Add(new(table, 0, true, true, options.MaximumColumns));
            return builder.Finish().Tables[0].ColumnCount == Math.Min(span, limit);
        });

    /// <summary>A code block's tabs are refused exactly when they are wider than the block allows.</summary>
    [Test]
    public void CodeTabLimitFollowsTheBlock() =>
        Gen.Select(Gen.Int[0, MaximumTabs], Gen.Int[0, MaximumTabs]).Sample(
            static (tabs, limit) =>
            {
                var code = new PdfFlowCodeBlock("\tx") { TabSpaces = tabs, MaximumTabSpaces = limit, Overflow = PdfCodeOverflow.Wrap };
                return Accepts(code) == tabs <= limit;
            },
            iter: Documents);

    /// <summary>A spanning cell is refused exactly when it reaches past the column the table allows.</summary>
    [Test]
    public void SpanLimitFollowsTheTable() =>
        Gen.Select(Gen.Int[2, MaximumSpan], Gen.Int[1, MaximumSpan]).Sample(
            static (span, limit) =>
            {
                var table = new PdfFlowTable([new([new PdfTableCell("x") { ColumnSpan = span }])])
                {
                    ColumnSizing = [.. Enumerable.Repeat(PdfTableColumnWidth.Auto, span)],
                    MaximumSpannedColumns = limit,
                };
                return Accepts(table) == span <= limit;
            },
            iter: Documents);

    /// <summary>A very tall row is written when the table allows its pages, and refused when it does not.</summary>
    [Test]
    public void RowPageLimitFollowsTheTable() =>
        Gen.Select(Gen.Bool, Gen.Int[1, FewPages]).Sample(
            static (generous, few) =>
            {
                var table = new PdfFlowTable([new([new PdfTableCell("x")]) { Height = TallRow }]) { MaximumPagesPerRow = generous ? ManyPages : few };
                return Accepts(table) == generous;
            },
            iter: Documents);

    /// <summary>A table limit that allows nothing is an argument error.</summary>
    [Test]
    public void TableLimitsMustBePositive() =>
        Gen.Select(Gen.Int[int.MinValue, 0], Gen.Bool).Sample(
            static (limit, pages) =>
            {
                var table = new PdfFlowTable([new([new PdfTableCell("x")])]);
                return !Accepts(pages ? table with { MaximumPagesPerRow = limit } : table with { MaximumSpannedColumns = limit });
            },
            iter: Documents);

    /// <summary>A dotted leader draws as many marks as fit, up to the composition's limit.</summary>
    [Test]
    public void LeaderMarkLimitFollowsTheComposition() =>
        Gen.Int[0, FewMarks].Sample(
            static limit =>
            {
                var creator = CompositionKit.CreateCreator(false);
                var paragraph = PdfParagraph.Of(PdfTab.Instance, new PdfRun("end")) with
                {
                    Format = new() { TabStops = [new PdfTabStop(LeaderStop, PdfTabAlignment.Left, PdfTabLeader.Dots)] },
                };
                var composition = CompositionKit.Compose(creator, PageHeight, paragraph) with { MaximumLeaderMarks = limit };
                var texts = CompositionKit.Layout(composition).Pages[0].Commands.OfType<TextCommand>();
                var marks = texts.Where(static t => t.Text.Trim('.', ' ').Length == 0).Sum(static t => t.Text.Count(static c => c == '.'));
                return marks == limit;
            },
            iter: Documents);

    /// <summary>Short Markdown rows are filled with no more empty cells than the options allow.</summary>
    [Test]
    public void EmptyCellLimitFollowsOptions() =>
        Gen.Select(Gen.Int[1, FewRows], Gen.Int[0, FewRows * (FilledColumns - 1)]).Sample(static (rows, limit) =>
        {
            var markdown = $"|a|b|c|d|\n|-|-|-|-|\n{string.Concat(Enumerable.Repeat("|x|\n", rows))}";
            var grid = PdfMarkdown.Convert(markdown, new() { MaximumEmptyTableCells = limit }, CancellationToken.None).Blocks.OfType<PdfGrid>().Single();
            var filled = grid.Rows.Sum(static r => r.Cells.Count) - FilledColumns - rows;
            return filled == Math.Min(limit, rows * (FilledColumns - 1));
        });

    /// <summary>A footnote is repeated only as far as the options' limit on copied text allows.</summary>
    [Test]
    public void RepeatedTextLimitFollowsOptions() =>
        Gen.Select(Gen.Int[1, FewRows], Gen.Bool).Sample(static (uses, generous) =>
        {
            var markdown = $"{string.Concat(Enumerable.Repeat("x[^n] ", uses))}\n\n[^n]: note\n";
            var options = new PdfMarkdownOptions { MaximumRepeatedCharacters = generous ? int.MaxValue : 0 };
            var paragraph = PdfMarkdown.Convert(markdown, options, CancellationToken.None).Blocks.OfType<PdfParagraph>().Single();
            return paragraph.Inlines.OfType<PdfFootnote>().Count() == (generous ? uses : 1);
        });

    /// <summary>A document draws no more nested streams than it was opened to allow.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public Task DrawLimitFollowsOpenOptions() =>
        Gen.Select(Gen.Int[1, FewRows], Gen.Int[0, FewRows]).SampleAsync(
            static async (draws, limit) =>
            {
                var content = string.Concat(Enumerable.Repeat("1 0 0 1 20 0 cm /F Do ", draws));
                var bytes = StructureDocuments.Build(
                    string.Empty,
                    "/Contents 4 0 R /Resources << /XObject << /F 5 0 R >> >>",
                    [
                        MiniPdf.Stream(string.Empty, content),
                        MiniPdf.Stream("/Subtype /Form /BBox [0 0 20 20] /Resources << /Font << /T 6 0 R >> >>", "BT /T 10 Tf (x) Tj ET"),
                        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
                    ]);
                using var document = PdfDocumentReader.OpenWith(bytes, new() { MaximumNestedDraws = limit });
                var page = await PdfDocumentText.GetTextPageAsync(document, 0, CancellationToken.None);
                await Assert.That(page.Text.Count(static c => c == 'x')).IsEqualTo(Math.Min(draws, limit));
            },
            iter: Documents);

    /// <summary>A stream that belongs to no opened document is drawn under the default limit.</summary>
    [Test]
    public void StreamsOfNoOpenedDocumentUseTheDefaultLimit() =>
        Gen.Bool.Sample(static owned =>
        {
            using var document = StructureDocuments.OpenPage(string.Empty, string.Empty);
            document.Objects.Context = null;
            var stream = new PdfStream(new(owned ? document.Objects : null), []);
            return new DrawNesting().TryEnter(stream);
        });

    /// <summary>Writes one block into a new document.</summary>
    /// <param name="block">The block.</param>
    /// <returns><see langword="false"/> when the block is refused as an argument.</returns>
    private static bool Accepts(PdfFlowBlock block)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        try
        {
            _ = creator.AddFlow([block], CancellationToken.None);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
