// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the row grid used by the HTML and Markdown writers.</summary>
public sealed class SemanticTableFuzzTests
{
    /// <summary>The largest row or column count in the generated tables.</summary>
    private const int MaxSize = 3;

    /// <summary>Only rectangular, nonempty grids with at most one header row fit a pipe table.</summary>
    [Test]
    public void MarkdownChoosesARepresentationThatFitsTheGrid() =>
        Gen.Select(Gen.Int[0, MaxSize], Gen.Int[0, MaxSize], Gen.Int[0, MaxSize], Gen.Bool, Gen.Bool).Sample(static (rows, width, headers, irregular, merged) =>
        {
            var table = Node(PdfSemanticRole.Table);
            var group = Node(PdfSemanticRole.TableRowGroup);
            table.Add(Node(PdfSemanticRole.Caption, "Caption"));
            table.Add(group);
            for (var row = 0; row < rows; row++)
            {
                group.Add(Row(width + (irregular && row > 0 ? 1 : 0), row < headers, merged));
            }

            var grid = new SemanticTable(table);
            var headerCount = width == 0 ? 0 : Math.Min(headers, rows);
            var simple = rows > 0 && width > 0 && !merged && (!irregular || rows <= 1) && headerCount <= 1;
            var output = new StringBuilder();
            SemanticMarkdownWriter.WritePage(new(0, PdfNodeOrigin.Tagged, [table], null), SemanticContext.Of(null), output);
            return grid.HeaderRows == headerCount && grid.IsSimple == simple && grid.Rows.Count == rows && grid.Captions.Single().Text == "Caption"
                && output.ToString().Contains("<table>", StringComparison.Ordinal) == !simple;
        });

    /// <summary>Captions, header scope and independent row and column spans are written as HTML, not as cell text.</summary>
    [Test]
    public void HtmlPreservesTableSemantics() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Enum<PdfTableScope>()).Sample(static (rowSpan, colSpan, scope) =>
        {
            var table = Node(PdfSemanticRole.Table);
            table.Add(Node(PdfSemanticRole.Caption, "<title>"));
            var row = Node(PdfSemanticRole.TableRow);
            var cell = Node(PdfSemanticRole.TableHeaderCell, "<cell>");
            cell.RowSpan = rowSpan ? MaxSize : 1;
            cell.ColumnSpan = colSpan ? MaxSize : 1;
            cell.Scope = scope;
            row.Add(cell);
            table.Add(row);
            var output = new StringBuilder();
            SemanticHtmlWriter.WriteTable(new(table), output);
            var html = output.ToString();
            return html.Contains("<caption>&lt;title&gt;</caption>", StringComparison.Ordinal) && html.Contains("&lt;cell&gt;</th>", StringComparison.Ordinal)
                && html.Contains("rowspan=", StringComparison.Ordinal) == rowSpan && html.Contains("colspan=", StringComparison.Ordinal) == colSpan
                && html.Contains("scope=\"row\"", StringComparison.Ordinal) == (scope == PdfTableScope.Row)
                && html.Contains("scope=\"col\"", StringComparison.Ordinal) == (scope == PdfTableScope.Column);
        });

    /// <summary>Makes a row with one non-cell child and a chosen number of actual cells.</summary>
    /// <param name="width">The number of cells.</param>
    /// <param name="header">Whether they are headers.</param>
    /// <param name="merged">Whether the cells span columns.</param>
    /// <returns>The row.</returns>
    private static PdfSemanticNode Row(int width, bool header, bool merged)
    {
        var row = Node(PdfSemanticRole.TableRow);
        row.Add(Node(PdfSemanticRole.Paragraph));
        for (var i = 0; i < width; i++)
        {
            var cell = Node(header ? PdfSemanticRole.TableHeaderCell : PdfSemanticRole.TableCell, "data");
            cell.ColumnSpan = merged ? MaxSize : 1;
            row.Add(cell);
        }

        return row;
    }

    /// <summary>Makes a node on the test page.</summary>
    /// <param name="role">The semantic role.</param>
    /// <param name="text">Its direct text.</param>
    /// <returns>The node.</returns>
    private static PdfSemanticNode Node(PdfSemanticRole role, string text = "") => new(role, PdfNodeOrigin.Tagged, 0) { Text = text };
}
