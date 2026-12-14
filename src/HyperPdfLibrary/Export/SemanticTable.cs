// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>A table node's rows and captions, flattened out of its row groups.</summary>
[DebuggerDisplay("SemanticTable: {Rows.Count} rows")]
internal sealed class SemanticTable
{
    /// <summary>Initializes a new instance of the <see cref="SemanticTable"/> class.</summary>
    /// <param name="table">The table node.</param>
    internal SemanticTable(PdfSemanticNode table)
    {
        foreach (var child in table.Children)
        {
            Add(child);
        }

        while (HeaderRows < Rows.Count && Rows[HeaderRows].Count > 0 && Rows[HeaderRows].TrueForAll(static c => c.Role == PdfSemanticRole.TableHeaderCell))
        {
            HeaderRows++;
        }
    }

    /// <summary>Gets the rows, each a list of its cells.</summary>
    internal List<List<PdfSemanticNode>> Rows { get; } = [];

    /// <summary>Gets the captions.</summary>
    internal List<PdfSemanticNode> Captions { get; } = [];

    /// <summary>Gets how many rows at the top hold only header cells.</summary>
    internal int HeaderRows { get; }

    /// <summary>Gets a value indicating whether the table is a plain grid: no merged cells, every row as wide, and at most one header row.</summary>
    internal bool IsSimple
    {
        get
        {
            if (Rows.Count == 0 || HeaderRows > 1)
            {
                return false;
            }

            var width = Rows[0].Count;
            return width > 0 && Rows.TrueForAll(r => r.Count == width && r.TrueForAll(static c => c.RowSpan <= 1 && c.ColumnSpan <= 1));
        }
    }

    /// <summary>Adds a child of the table or of a row group.</summary>
    /// <param name="node">The child.</param>
    private void Add(PdfSemanticNode node)
    {
        if (node.Role == PdfSemanticRole.Caption)
        {
            Captions.Add(node);
            return;
        }

        if (node.Role == PdfSemanticRole.TableRow)
        {
            var cells = new List<PdfSemanticNode>(node.Children.Count);
            foreach (var cell in node.Children)
            {
                if (cell.Role is PdfSemanticRole.TableCell or PdfSemanticRole.TableHeaderCell)
                {
                    cells.Add(cell);
                }
            }

            Rows.Add(cells);
            return;
        }

        foreach (var child in node.Children)
        {
            Add(child);
        }
    }
}
