// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Composition;

/// <summary>Turns a document's blocks, in reading order, into composition blocks, joining paragraphs and tables over page ends.</summary>
[DebuggerDisplay("CompositionBuilder: {Blocks.Count} blocks")]
internal sealed class CompositionBuilder
{
    /// <summary>How far, in points, a paragraph's left edge may move between pages and still read as the same paragraph.</summary>
    private const float ContinuationSlack = 4F;

    /// <summary>The deepest heading level.</summary>
    private const int DeepestHeading = 6;

    /// <summary>The options.</summary>
    private readonly PdfReconstructionOptions _options;

    /// <summary>The last paragraph of a page, held back in case the next page goes on with it.</summary>
    private HeldParagraph? _paragraph;

    /// <summary>The table being built, held back in case the next page goes on with it.</summary>
    private HeldTable? _table;

    /// <summary>Initializes a new instance of the <see cref="CompositionBuilder"/> class.</summary>
    /// <param name="options">The options.</param>
    internal CompositionBuilder(PdfReconstructionOptions options) => _options = options;

    /// <summary>Gets the blocks made.</summary>
    internal List<PdfBlock> Blocks { get; } = [];

    /// <summary>Gets the notes.</summary>
    internal List<PdfReconstructionNote> Notes { get; } = [];

    /// <summary>Adds a block of a page.</summary>
    /// <param name="node">The block.</param>
    /// <param name="pageIndex">The page.</param>
    /// <param name="first">Whether it is the first block on its page.</param>
    /// <param name="last">Whether it is the last block on its page.</param>
    internal void Add(PdfSemanticNode node, int pageIndex, bool first, bool last)
    {
        if (node.Role == PdfSemanticRole.Table)
        {
            FlushParagraph();
            AddTable(new(node, pageIndex, first, last, _options.MaximumTableColumns));
            return;
        }

        FlushTable();
        if (node.Role == PdfSemanticRole.Paragraph)
        {
            AddParagraph(node, pageIndex, first, last);
            return;
        }

        FlushParagraph();
        Convert(node, pageIndex, Blocks);
    }

    /// <summary>Adds what is held back.</summary>
    internal void Finish()
    {
        FlushParagraph();
        FlushTable();
    }

    /// <summary>Makes a node's inline content: text runs and links with safe addresses.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The inlines.</returns>
    private static List<PdfInline> Inlines(PdfSemanticNode node)
    {
        var inlines = new List<PdfInline>();
        foreach (var piece in SemanticInline.Read(node))
        {
            // A file may give a link an empty address, which a composition cannot link to.
            inlines.Add(piece.Uri is { } uri && !string.IsNullOrWhiteSpace(uri) && SemanticInline.IsSafe(uri)
                ? PdfHyperlink.To(PdfLinkTarget.ToUri(uri), piece.Text)
                : new PdfRun(piece.Text));
        }

        return inlines;
    }

    /// <summary>Makes a grid row from a table row.</summary>
    /// <param name="row">The row's cells.</param>
    /// <returns>The row.</returns>
    private static PdfGridRow MakeRow(List<PdfSemanticNode> row)
    {
        var cells = new List<PdfGridCell>(row.Count);
        foreach (var cell in row)
        {
            cells.Add(new([new PdfParagraph(Inlines(cell))]) { ColumnSpan = Math.Max(cell.ColumnSpan, 1), RowSpan = Math.Max(cell.RowSpan, 1) });
        }

        return new(cells);
    }

    /// <summary>Makes the rows of a table fragment.</summary>
    /// <param name="fragment">The fragment.</param>
    /// <returns>The rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static List<PdfGridRow> MakeRows(TableFragment fragment) => fragment.Table.Rows.ConvertAll(MakeRow);

    /// <summary>Adds a paragraph, joining it to the previous page's last paragraph when it goes on from it.</summary>
    /// <param name="node">The paragraph.</param>
    /// <param name="pageIndex">The page it belongs to.</param>
    /// <param name="first">Whether it is the first block on its page.</param>
    /// <param name="last">Whether it is the last block on its page.</param>
    private void AddParagraph(PdfSemanticNode node, int pageIndex, bool first, bool last)
    {
        var inlines = Inlines(node);
        var text = SemanticInline.PlainText(node).TrimEnd();
        if (first && _paragraph is { } held && held.PageIndex == pageIndex - 1 && held.EndsMidSentence && Math.Abs(held.Left - node.Bounds.Left) <= ContinuationSlack)
        {
            held.Inlines.Add(new PdfRun(" "));
            held.Inlines.AddRange(inlines);
            _paragraph = held with { Text = text, PageIndex = pageIndex };
        }
        else
        {
            FlushParagraph();
            _paragraph = new(inlines, node.Bounds.Left, text, pageIndex);
        }

        // Only a page's last paragraph can go on over the page end.
        if (last)
        {
            return;
        }

        FlushParagraph();
    }

    /// <summary>Adds a table, joining it to the table being built when it goes on from it.</summary>
    /// <param name="fragment">The table.</param>
    private void AddTable(TableFragment fragment)
    {
        if (_table is { } held && Continues(held, fragment))
        {
            var skip = 0;
            while (skip < held.First.Table.HeaderRows && skip < fragment.Table.Rows.Count && fragment.HasSameRow(held.First, skip))
            {
                skip++;
            }

            for (var r = skip; r < fragment.Table.Rows.Count; r++)
            {
                held.Rows.Add(MakeRow(fragment.Table.Rows[r]));
            }

            _table = held with { Last = fragment };
            return;
        }

        FlushTable();
        _table = new(fragment, MakeRows(fragment));
    }

    /// <summary>Determines whether a table goes on from the held one: it ends one page, the table starts the next, and they have as many columns.</summary>
    /// <param name="held">The held table.</param>
    /// <param name="fragment">The table.</param>
    /// <returns><see langword="true"/> to join them.</returns>
    private bool Continues(HeldTable held, TableFragment fragment) =>
        _options.JoinTablesAcrossPages && held.Last.IsLastOnPage && fragment.IsFirstOnPage
        && fragment.PageIndex == held.Last.PageIndex + 1 && fragment.ColumnCount == held.First.ColumnCount;

    /// <summary>Adds the held paragraph, if there is one.</summary>
    private void FlushParagraph()
    {
        if (_paragraph is not { } held)
        {
            return;
        }

        Blocks.Add(new PdfParagraph(held.Inlines));
        _paragraph = null;
    }

    /// <summary>Adds the held table, if there is one.</summary>
    private void FlushTable()
    {
        if (_table is not { } held)
        {
            return;
        }

        var columns = new PdfGridColumn[Math.Max(held.First.ColumnCount, 1)];
        Array.Fill(columns, PdfGridColumn.Star(1F));
        Blocks.Add(new PdfGrid(columns, held.Rows) { HeaderRows = held.First.Table.HeaderRows });
        _table = null;
    }

    /// <summary>Converts a block that is neither a paragraph nor a table.</summary>
    /// <param name="node">The block.</param>
    /// <param name="pageIndex">The page.</param>
    /// <param name="output">Receives the blocks.</param>
    private void Convert(PdfSemanticNode node, int pageIndex, List<PdfBlock> output)
    {
        switch (node.Role)
        {
            case PdfSemanticRole.Heading:
            {
                output.Add(new PdfParagraph(Inlines(node)) { Style = PdfStyleNames.GetHeading(Math.Clamp(node.Level, 1, DeepestHeading)) });
                break;
            }

            case PdfSemanticRole.List or PdfSemanticRole.TableOfContents:
            {
                output.Add(MakeList(node, pageIndex));
                break;
            }

            case PdfSemanticRole.Quote:
            {
                var start = output.Count;
                ConvertChildren(node, pageIndex, output);
                for (var i = start; i < output.Count; i++)
                {
                    output[i] = output[i] is PdfParagraph { Style: null } paragraph ? paragraph with { Style = PdfStyleNames.Quote } : output[i];
                }

                break;
            }

            default:
            {
                ConvertOther(node, pageIndex, output);
                break;
            }
        }
    }

    /// <summary>Converts a figure, form field, group, table, paragraph or other block.</summary>
    /// <param name="node">The block.</param>
    /// <param name="pageIndex">The page.</param>
    /// <param name="output">Receives the blocks.</param>
    private void ConvertOther(PdfSemanticNode node, int pageIndex, List<PdfBlock> output)
    {
        switch (node.Role)
        {
            case PdfSemanticRole.Figure:
            {
                AddFigure(node, pageIndex, output);
                break;
            }

            case PdfSemanticRole.FormField:
            {
                Note(node, pageIndex, "Form fields are not rebuilt; the field was left out.");
                break;
            }

            case PdfSemanticRole.Group or PdfSemanticRole.ListBody or PdfSemanticRole.TableRowGroup:
            {
                ConvertChildren(node, pageIndex, output);
                break;
            }

            case PdfSemanticRole.Table:
            {
                var fragment = new TableFragment(node, pageIndex, false, false, _options.MaximumTableColumns);
                var columns = new PdfGridColumn[Math.Max(fragment.ColumnCount, 1)];
                Array.Fill(columns, PdfGridColumn.Star(1F));
                output.Add(new PdfGrid(columns, MakeRows(fragment)) { HeaderRows = fragment.Table.HeaderRows });
                break;
            }

            default:
            {
                output.Add(new PdfParagraph(Inlines(node)));
                break;
            }
        }
    }

    /// <summary>Converts a node's children.</summary>
    /// <param name="node">The node.</param>
    /// <param name="pageIndex">The page.</param>
    /// <param name="output">Receives the blocks.</param>
    private void ConvertChildren(PdfSemanticNode node, int pageIndex, List<PdfBlock> output)
    {
        if (node.Children.Count == 0)
        {
            output.Add(new PdfParagraph(Inlines(node)));
            return;
        }

        foreach (var child in node.Children)
        {
            if (child.Role != PdfSemanticRole.Artifact && child.Pagination == PdfPaginationKind.None)
            {
                Convert(child, pageIndex, output);
            }
        }
    }

    /// <summary>Makes a list, its items' labels left to the list's own numbering.</summary>
    /// <param name="node">The list.</param>
    /// <param name="pageIndex">The page.</param>
    /// <returns>The rebuilt list.</returns>
    private PdfList MakeList(PdfSemanticNode node, int pageIndex)
    {
        var items = new List<PdfListItem>();
        foreach (var item in node.Children)
        {
            if (item.Role == PdfSemanticRole.Caption)
            {
                continue;
            }

            var body = SemanticInline.GetItemBody(item, out var inlineOnly);
            var blocks = new List<PdfBlock>();
            if (inlineOnly)
            {
                blocks.Add(new PdfParagraph(Inlines(item)));
            }
            else
            {
                foreach (var child in body)
                {
                    Convert(child, pageIndex, blocks);
                }
            }

            items.Add(new(blocks));
        }

        var kind = SemanticMarkdownWriter.IsOrdered(node.ListNumbering) ? PdfListKind.Numbered : PdfListKind.Bullet;
        return new(kind, items);
    }

    /// <summary>Adds a figure's stand-in block, or reports it.</summary>
    /// <param name="node">The figure.</param>
    /// <param name="pageIndex">The page.</param>
    /// <param name="output">Receives the block.</param>
    private void AddFigure(PdfSemanticNode node, int pageIndex, List<PdfBlock> output)
    {
        if (_options.FigureFallback?.Invoke(node) is { } block)
        {
            output.Add(block);
            return;
        }

        var description = node.AlternateText is { Length: > 0 } alternate ? $" described as \"{alternate}\"" : string.Empty;
        Note(node, pageIndex, $"The figure{description} was not rebuilt; give a figure fallback to carry it over.");
    }

    /// <summary>Adds a note.</summary>
    /// <param name="node">The content.</param>
    /// <param name="pageIndex">The page.</param>
    /// <param name="message">What was done with it.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Note(PdfSemanticNode node, int pageIndex, string message) => Notes.Add(new(pageIndex, node.Bounds, node.Role, node.Origin, message));

    /// <summary>A page's last paragraph, held back.</summary>
    /// <param name="Inlines">Its inlines.</param>
    /// <param name="Left">Its left edge.</param>
    /// <param name="Text">Its text, to see whether it stops mid-sentence.</param>
    /// <param name="PageIndex">The last page this paragraph reached.</param>
    private sealed record HeldParagraph(List<PdfInline> Inlines, float Left, string Text, int PageIndex)
    {
        /// <summary>The characters that end a sentence, after which a paragraph is not continued on the next page.</summary>
        private const string SentenceEnds = ".!?:;";

        /// <summary>Gets a value indicating whether the text stops mid-sentence.</summary>
        public bool EndsMidSentence => Text.Length > 0 && !SentenceEnds.Contains(Text[^1], StringComparison.Ordinal);
    }

    /// <summary>The table being built.</summary>
    /// <param name="First">Its first fragment, whose header rows later fragments repeat.</param>
    /// <param name="Rows">Its rows so far.</param>
    private sealed record HeldTable(TableFragment First, List<PdfGridRow> Rows)
    {
        /// <summary>Gets its last fragment.</summary>
        public TableFragment Last { get; init; } = First;
    }
}
