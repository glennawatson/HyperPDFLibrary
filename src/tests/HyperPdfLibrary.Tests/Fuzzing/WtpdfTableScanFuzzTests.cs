// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks regularity of grouped and ungrouped rows using declared row and column spans.</summary>
public sealed class WtpdfTableScanFuzzTests
{
    /// <summary>A span may occupy all rows of its group, but may not end in a different group.</summary>
    [Test]
    public void RowSpansEndWithinTheirGroup() =>
        Gen.Select(Gen.OneOf("THead", "TFoot", "TBody"), Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (groupName, extra, split, ragged) =>
        {
            const int depth = 3;
            var table = Element("Table");
            var group = Element(groupName, table);
            var inner = Element("TBody", group);
            _ = Element("Caption", group);
            var initial = Element("TR", inner);
            var width = extra + 1;
            AddCell(initial, depth, width);
            var other = split ? table : inner;
            for (var i = 1; i < depth; i++)
            {
                var row = Element("TR", other);
                if (ragged)
                {
                    AddCell(row, 1, width);
                }
            }

            List<PdfWtpdfFinding> findings = [];
            WtpdfTableScan.Check(table, findings);
            return findings.Count == (ragged || split ? 1 : 0) && findings.TrueForAll(static f => f.Clause == "8.2.5.26");
        });

    /// <summary>Rows differing by a whole unsigned 32-bit range are not regular even if their low bits match.</summary>
    [Test]
    public void WidthComparisonsDoNotWrap() =>
        Gen.Byte.Sample(static width =>
        {
            const int excess = 2;
            var table = Element("Table");
            var wide = Element("TR", table);
            AddCell(wide, 1, int.MaxValue);
            AddCell(wide, 1, int.MaxValue);
            AddCell(wide, 1, width + excess + 1);
            AddCell(Element("TR", table), 1, width + 1);
            List<PdfWtpdfFinding> findings = [];
            WtpdfTableScan.Check(table, findings);
            return findings is [{ Clause: "8.2.5.26" }];
        });

    /// <summary>Creates a table tag with a marked content kid beside any nested elements.</summary>
    /// <param name="type">The tag's mapped type.</param>
    /// <param name="parent">The tag to attach it to.</param>
    /// <returns>The new tag.</returns>
    internal static PdfStructureElement Element(string type, PdfStructureElement? parent = null)
    {
        var element = new PdfStructureElement(new(null), default, parent) { MappedType = type };
        element.AddKid(new(PdfStructureKidKind.MarkedContent, null, 0, 0, default, default));
        parent?.AddKid(new(PdfStructureKidKind.Element, element, 0, -1, default, default));
        return element;
    }

    /// <summary>Creates a cell with the requested spans.</summary>
    /// <param name="row">The parent row.</param>
    /// <param name="rows">Its row span.</param>
    /// <param name="columns">Its column span.</param>
    private static void AddCell(PdfStructureElement row, int rows, int columns) =>
        Element("TD", row).Attributes = PdfStructureAttributes.None with { RowSpan = rows, ColumnSpan = columns };
}
