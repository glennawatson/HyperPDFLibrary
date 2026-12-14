// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Export;

/// <summary>Checks placing a table fragment's cells.</summary>
public sealed class TableFragmentTests
{
    /// <summary>The span of the wide cell.</summary>
    private const int Wide = 2;

    /// <summary>The number of columns of the test table.</summary>
    private const int Columns = 3;

    /// <summary>Cells with no column of their own follow the cell before them, past its span.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CellsWithoutColumnsFollowOneAnother()
    {
        var wide = Node(PdfSemanticRole.TableCell, "Wide");
        wide.ColumnSpan = Wide;
        var last = Node(PdfSemanticRole.TableCell, "Last");
        var row = Node(PdfSemanticRole.TableRow, string.Empty);
        row.Add(wide);
        row.Add(last);
        var table = Node(PdfSemanticRole.Table, string.Empty);
        table.Add(row);

        var fragment = new TableFragment(table, 0, true, true, PdfTableReadOptions.Default.MaximumColumns);

        await Assert.That(fragment.Positions[wide]).IsEqualTo((0, 0));
        await Assert.That(fragment.Positions[last]).IsEqualTo((0, Wide));
        await Assert.That(fragment.ColumnCount).IsEqualTo(Columns);
    }

    /// <summary>Makes a node.</summary>
    /// <param name="role">The role.</param>
    /// <param name="text">The text.</param>
    /// <returns>The node.</returns>
    private static PdfSemanticNode Node(PdfSemanticRole role, string text) => new(role, PdfNodeOrigin.Inferred, 0) { Text = text };
}
