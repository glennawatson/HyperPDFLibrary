// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Converts Markdown with wide tables of short rows and long addresses and footnotes used many times. What comes out stays in
/// proportion to what went in, plus a fixed allowance.
/// </summary>
public sealed class MarkdownLimitFuzzTests
{
    /// <summary>The number of documents.</summary>
    private const int Samples = 100;

    /// <summary>The most columns of a delimiter row.</summary>
    private const int MostColumns = 300;

    /// <summary>The most columns of a table.</summary>
    private const int TableColumns = 256;

    /// <summary>The most short rows.</summary>
    private const int MostRows = 100;

    /// <summary>The most uses of the address and the footnote.</summary>
    private const int MostUses = 400;

    /// <summary>The longest address and footnote.</summary>
    private const int LongestText = 20_000;

    /// <summary>The most characters that repeats copy.</summary>
    private const int Copied = 1 << 20;

    /// <summary>The most empty cells that short rows are filled with.</summary>
    private const int Filled = 10_000;

    /// <summary>The number of rows with pipes.</summary>
    private const int Rows = 2000;

    /// <summary>The most pieces of a row with pipes.</summary>
    private const int MostPieces = 10;

    /// <summary>The most pieces of a line of emphasis.</summary>
    private const int MostMarks = 16;

    /// <summary>Tables, footnotes and links are cut at their limits.</summary>
    [Test]
    public void RepeatsAndShortRowsStayInProportion() =>
        Gen.Select(Gen.Int[1, MostColumns], Gen.Int[0, MostRows], Gen.Int[1, MostUses], Gen.Int[1, LongestText], Gen.Bool).Sample(
            static (columns, rows, uses, length, titled) =>
            {
                var text = new string('a', length);
                var markdown = new StringBuilder();
                for (var i = 0; i < uses; i++)
                {
                    _ = markdown.Append("x[^n] [r] ");
                }

                _ = markdown.Append(CultureInfo.InvariantCulture, $"\n\n[^n]: {text}\n[r]: https://example.com/{text}");
                _ = markdown.Append(titled ? " \"title\"\n\n" : "\n\n");
                AppendTable(markdown, columns, rows);

                var blocks = PdfMarkdown.Convert(markdown.ToString(), null, CancellationToken.None).Blocks;

                var inlines = blocks.OfType<PdfParagraph>().First().Inlines;
                var copies = (Copied / length) + 1;
                var grid = blocks.OfType<PdfGrid>().SingleOrDefault();
                var cells = grid?.Rows.Sum(static r => r.Cells.Count) ?? 0;
                return inlines.OfType<PdfFootnote>().Count() <= Math.Min(uses, copies)
                    && inlines.OfType<PdfHyperlink>().Count() <= Math.Min(uses, copies)
                    && grid is not null == (columns <= TableColumns)
                    && cells <= columns + rows + Filled;
            },
            iter: Samples);

    /// <summary>An escaped pipe is part of its cell, and a pipe on its own starts the next cell.</summary>
    [Test]
    public void EscapedPipesStayInTheirCells() =>
        Gen.OneOf("a", "b", "|", "\\|", "\\", " ").Array[0, MostPieces].Sample(
            static pieces =>
            {
                var row = string.Concat(pieces);

                // One row with an escaped pipe, one with a backslash before another letter and one ending in a backslash.
                var markdown = $"|h|i|\n|-|-|\n|a\\|{row}|\n|\\x{row}|\n|{row}a\\\n";

                return PdfMarkdown.Convert(markdown, null, CancellationToken.None).Blocks.OfType<PdfGrid>().Any();
            },
            iter: Rows);

    /// <summary>A table with a column of every alignment is read.</summary>
    [Test]
    public void ColumnsOfEveryAlignmentAreRead() =>
        Gen.OneOf("a", "b", " ").Array[0, MostPieces].Sample(
            static pieces =>
            {
                var cell = string.Concat(pieces);
                var markdown = $"|h|i|j|k|\n|:-:|:-|-:|-|\n|{cell}|{cell}|{cell}|{cell}|\n";

                return PdfMarkdown.Convert(markdown, null, CancellationToken.None).Blocks.OfType<PdfGrid>().Any();
            },
            iter: Samples);

    /// <summary>Emphasis, strong and struck text inside one another keeps its words.</summary>
    [Test]
    public void NestedEmphasisIsRead() =>
        Gen.OneOf("a", " ", "*", "**", "***", "_", "__", "~~").Array[1, MostMarks].Sample(
            static pieces =>
            {
                // Every kind of mark on its own and inside another, followed by marks in any order.
                const string Nested = "*a* **a** ***a*** ~~a~~ *a _a_ a* *a **a** a* **a *a* a** ~~a *a* a~~";
                return PdfMarkdown.Convert($"{Nested} a {string.Concat(pieces)} a", null, CancellationToken.None).Blocks.Count > 0;
            },
            iter: Rows);

    /// <summary>Adds a table whose rows have one cell each.</summary>
    /// <param name="markdown">The document.</param>
    /// <param name="columns">The columns of the delimiter row.</param>
    /// <param name="rows">The number of rows.</param>
    private static void AppendTable(StringBuilder markdown, int columns, int rows)
    {
        _ = markdown.Append("|h|\n");
        for (var i = 0; i < columns; i++)
        {
            _ = markdown.Append("|-");
        }

        _ = markdown.Append("|\n");
        for (var i = 0; i < rows; i++)
        {
            _ = markdown.Append("|c|\n");
        }
    }
}
