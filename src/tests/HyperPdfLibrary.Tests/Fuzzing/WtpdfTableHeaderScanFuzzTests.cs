// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks explicit header IDs, inferred scope and header grid boundaries.</summary>
public sealed class WtpdfTableHeaderScanFuzzTests
{
    /// <summary>The ID used by the cell naming its header.</summary>
    private const string HeaderId = "named";

    /// <summary>The table tag's standard type.</summary>
    private const string Table = "Table";

    /// <summary>A data cell without Headers only needs the entry when a header actually labels it.</summary>
    [Test]
    public void HeaderScopeMustPointTowardsTheCell() =>
        Gen.Select(Gen.Enum<PdfTableScope>(), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (scope, above, match, dataHeader) =>
        {
            var table = WtpdfTableScanFuzzTests.Element(Table);
            var top = WtpdfTableScanFuzzTests.Element("TR", table);
            var bottom = WtpdfTableScanFuzzTests.Element("TR", table);
            var corner = WtpdfTableScanFuzzTests.Element("TD", top);
            var topRight = WtpdfTableScanFuzzTests.Element(above ? "TH" : "TD", top);
            var bottomLeft = WtpdfTableScanFuzzTests.Element(above ? "TD" : "TH", bottom);
            var target = WtpdfTableScanFuzzTests.Element("TD", bottom);
            var header = above ? topRight : bottomLeft;
            header.Attributes = PdfStructureAttributes.None with { Scope = scope };
            header.ElementId = HeaderId;
            corner.Attributes = PdfStructureAttributes.None with { Headers = [match ? HeaderId : "unknown"] };
            target.Attributes = PdfStructureAttributes.None with { Headers = dataHeader ? [HeaderId] : [] };
            List<PdfWtpdfFinding> findings = [];
            WtpdfTableHeaderScan.Check(table, [top, bottom], findings);
            var labels = scope is PdfTableScope.None or PdfTableScope.Both || scope == (above ? PdfTableScope.Column : PdfTableScope.Row);
            return findings.Count == (!match ? 1 : 0) + (labels && !dataHeader ? 1 : 0);
        });

    /// <summary>Only a header away from the first row and column must declare its scope.</summary>
    [Test]
    public void InteriorHeadersNeedScope() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Enum<PdfTableScope>()).Sample(static (last, header, scope) =>
        {
            var table = WtpdfTableScanFuzzTests.Element(Table);
            var top = WtpdfTableScanFuzzTests.Element("TR", table);
            var bottom = WtpdfTableScanFuzzTests.Element("TR", table);
            const int columns = 2;
            WtpdfTableScanFuzzTests.Element("TD", top).Attributes = PdfStructureAttributes.None with { ColumnSpan = columns };
            if (last)
            {
                _ = WtpdfTableScanFuzzTests.Element("TD", bottom);
            }

            WtpdfTableScanFuzzTests.Element(header ? "TH" : "TD", bottom).Attributes = PdfStructureAttributes.None with { Scope = scope };
            List<PdfWtpdfFinding> findings = [];
            WtpdfTableHeaderScan.Check(table, [top, bottom], findings);
            return findings.Count == (last && header && scope == PdfTableScope.None ? 1 : 0);
        });

    /// <summary>Empty and oversized grids are skipped without renting a position for every declared cell.</summary>
    [Test]
    public void SkippedGridsHaveNoHeaderFindings() =>
        Gen.Byte.Sample(static extra =>
        {
            const int maxPositions = 1 << 20;
            const int maxSpan = 256;
            var table = WtpdfTableScanFuzzTests.Element(Table);
            var row = WtpdfTableScanFuzzTests.Element("TR", table);
            List<PdfWtpdfFinding> findings = [];
            WtpdfTableHeaderScan.Check(table, [], findings);
            WtpdfTableHeaderScan.Check(table, [row], findings);
            WtpdfTableScanFuzzTests.Element("TH", row).Attributes = PdfStructureAttributes.None with { ColumnSpan = maxSpan + extra };
            var manyRows = new PdfStructureElement[(maxPositions / maxSpan) + 1 + extra];
            Array.Fill(manyRows, row);
            WtpdfTableHeaderScan.Check(table, manyRows, findings);
            return findings.Count == 0;
        });

    /// <summary>Searches across holes left by ragged rows, and skips columns occupied by row spans without stepping past the grid.</summary>
    [Test]
    public void RaggedRowsDoNotCreateHeaderLabels() =>
        Gen.Bool.Sample(static continues =>
        {
            var table = WtpdfTableScanFuzzTests.Element(Table);
            var top = WtpdfTableScanFuzzTests.Element("TR", table);
            var holder = WtpdfTableScanFuzzTests.Element("TH", top);
            holder.ElementId = HeaderId;
            const int throughMiddle = 2;
            holder.Attributes = PdfStructureAttributes.None with { Scope = PdfTableScope.Row, RowSpan = continues ? throughMiddle : 1 };
            WtpdfTableScanFuzzTests.Element("TD", top).Attributes = PdfStructureAttributes.None with { Headers = [HeaderId] };
            var middle = WtpdfTableScanFuzzTests.Element("TR", table);
            var bottom = WtpdfTableScanFuzzTests.Element("TR", table);
            _ = WtpdfTableScanFuzzTests.Element("TD", bottom);
            _ = WtpdfTableScanFuzzTests.Element("TD", bottom);
            _ = WtpdfTableScanFuzzTests.Element("TD", bottom);
            List<PdfWtpdfFinding> findings = [];
            WtpdfTableHeaderScan.Check(table, [top, middle, bottom], findings);
            _ = WtpdfTableScanFuzzTests.Element("TD", middle);
            _ = WtpdfTableScanFuzzTests.Element("TD", middle);
            WtpdfTableHeaderScan.Check(table, [top, middle], findings);
            return findings.Count == (continues ? 1 : 0);
        });
}
