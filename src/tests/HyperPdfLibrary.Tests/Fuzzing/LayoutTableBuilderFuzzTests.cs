// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how the inferred table builder recognises column headings and links them to cells.</summary>
public sealed class LayoutTableBuilderFuzzTests
{
    /// <summary>The largest generated grid dimension.</summary>
    private const int MaxDimension = 4;

    /// <summary>A first row can be a header when it contains text but no numeric cell. Empty rows and one-row grids have no headers.</summary>
    [Test]
    public void HeaderRecognitionAndCellLinksAgreeWithGridContents() =>
        Gen.Select(Gen.Int[1, MaxDimension], Gen.Int[0, MaxDimension], Gen.OneOf("Label", "678", string.Empty), Gen.Bool).Sample(static (rows, columns, label, merge) =>
        {
            var anchors = Enumerable.Range(0, rows * columns).ToArray();
            List<PlacedItem> placed = [];
            for (var row = 0; row < rows; row++)
            {
                for (var column = 0; column < columns; column++)
                {
                    var square = (row * columns) + column;
                    if (merge && row > 0 && column > 0)
                    {
                        anchors[square] = row * columns;
                    }

                    if (label.Length > 0 && (row > 0 || column == 0))
                    {
                        placed.Add(new(new(new(column, row, column + 1, row + 1), square, 0, label.Length), square));
                    }
                }
            }

            var table = LayoutTableBuilder.Create(label, default, rows, columns, anchors, placed.ToArray());
            var node = LayoutTableNodes.Make(new(PdfNodeOrigin.Inferred, 0, label, 1, false), label, table, new char[(label.Length + 1) * MaxDimension]);
            var header = rows > 1 && columns > 0 && label == "Label";
            return node.Children.Count == (columns == 0 ? 0 : rows) && table.HasHeaderRow == header
                && node.Children.SelectMany(static row => row.Children).All(cell => cell.Role == (header && cell.Row == 0 ? PdfSemanticRole.TableHeaderCell : PdfSemanticRole.TableCell)
                    && cell.Headers.Count == (header && cell.Row > 0 ? cell.ColumnSpan : 0));
        });
}
