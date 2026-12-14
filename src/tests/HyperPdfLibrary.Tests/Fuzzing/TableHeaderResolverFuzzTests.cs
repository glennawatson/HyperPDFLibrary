// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks rectangular header scope and explicit references against independent grid coordinates.</summary>
public sealed class TableHeaderResolverFuzzTests
{
    /// <summary>The height of the generated table.</summary>
    private const int RowCount = 2;

    /// <summary>Large tables keep explicit references but do not compare every cell with every other cell. Inferred groups can lack a structure element.</summary>
    [Test]
    public void LargeTablesKeepOnlyExplicitHeaders() =>
        Gen.Bool.Sample(
        static link =>
        {
            const int limit = 4096;
            var table = Node(PdfSemanticRole.Table);
            var group = Node(PdfSemanticRole.TableRowGroup);
            var row = Node(PdfSemanticRole.TableRow);
            table.Add(group);
            group.Add(row);
            var header = Node(PdfSemanticRole.TableHeaderCell);
            row.Add(header);
            var named = Node(PdfSemanticRole.TableHeaderCell);
            named.Element = WtpdfTableScanFuzzTests.Element("TH");
            named.Element.ElementId = "named";
            row.Add(named);
            for (var i = 0; i < limit; i++)
            {
                row.Add(Node(PdfSemanticRole.TableCell));
            }

            var cell = Node(PdfSemanticRole.TableCell);
            cell.Element = WtpdfTableScanFuzzTests.Element("TD");
            cell.Element.Attributes = PdfStructureAttributes.None with { Headers = link ? ["named"] : [] };
            row.Add(cell);
            TableHeaderResolver.Resolve(table);
            return cell.Headers.Count == (link ? 1 : 0) && cell.Headers.Contains(named) == link && header.Scope == PdfTableScope.Column;
        },
        iter: RowCount);

    /// <summary>Column headers cover the rows below them. Row headers cover later columns in the rows they span.</summary>
    [Test]
    public void ScopeUsesTheWholeSpan() =>
        Gen.Select(Gen.Int[1, FuzzInputs.MaximumTokens], Gen.Enum<PdfTableScope>(), Gen.Bool, Gen.Bool).Sample(static (width, scope, head, spansRows) =>
        {
            var table = Node(PdfSemanticRole.Table);
            var group = Node(PdfSemanticRole.TableRowGroup);
            group.Element = WtpdfTableScanFuzzTests.Element(head ? "THead" : "TBody");
            group.Element.Type = head ? PdfStructureType.TableHead : PdfStructureType.TableBody;
            table.Add(group);
            var first = Node(PdfSemanticRole.TableRow);
            var second = Node(PdfSemanticRole.TableRow);
            group.Add(first);
            table.Add(second);
            table.Add(Node(PdfSemanticRole.Paragraph));
            var header = Node(PdfSemanticRole.TableHeaderCell);
            header.Element = WtpdfTableScanFuzzTests.Element("TH");
            header.Element.Attributes = PdfStructureAttributes.None with { Scope = scope, ColumnSpan = width, RowSpan = spansRows ? RowCount : 1 };
            first.Add(header);
            first.Add(Node(PdfSemanticRole.Paragraph));
            var adjacent = Node(PdfSemanticRole.TableCell);
            first.Add(adjacent);
            var below = Node(PdfSemanticRole.TableCell);
            second.Add(below);
            TableHeaderResolver.Resolve(table);
            var rowScope = scope is PdfTableScope.Row or PdfTableScope.Both;
            var columnScope = scope is PdfTableScope.Column or PdfTableScope.Both or PdfTableScope.None;
            return adjacent.Column == width && below.Column == (spansRows ? width : 0) && adjacent.Headers.Contains(header) == rowScope
                && below.Headers.Contains(header) == (spansRows ? rowScope : columnScope) && !header.Headers.Contains(header);
        });

    /// <summary>An explicit header list overrides geometric guesses. Unknown, self and duplicate identifiers never add extra headers.</summary>
    [Test]
    public void ExplicitIdsOverrideScope() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (hasId, mentionsHeader, self) =>
        {
            var table = Node(PdfSemanticRole.Table);
            var row = Node(PdfSemanticRole.TableRow);
            table.Add(row);
            var header = Node(PdfSemanticRole.TableHeaderCell);
            header.Element = WtpdfTableScanFuzzTests.Element("TH");
            header.Element.ElementId = hasId ? "h" : null;
            var data = Node(PdfSemanticRole.TableCell);
            data.Element = WtpdfTableScanFuzzTests.Element("TD");
            data.Element.ElementId = self ? "self" : null;
            var target = mentionsHeader ? "h" : "absent";
            data.Element.Attributes = PdfStructureAttributes.None with { Headers = [target, "self", target] };
            row.Add(header);
            row.Add(data);
            TableHeaderResolver.Resolve(table);
            return data.Headers.Count == (hasId && mentionsHeader ? 1 : 0) && !data.Headers.Contains(data);
        });

    /// <summary>Creates a semantic node that has not yet been attached to a parent.</summary>
    /// <param name="role">The node's role.</param>
    /// <returns>The node.</returns>
    private static PdfSemanticNode Node(PdfSemanticRole role) => new(role, PdfNodeOrigin.Inferred, 0);
}
