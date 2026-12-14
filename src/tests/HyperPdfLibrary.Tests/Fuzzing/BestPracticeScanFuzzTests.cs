// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks tag advice against the parent, siblings and content of one structure element.</summary>
public sealed class BestPracticeScanFuzzTests
{
    /// <summary>The standard tag name for a caption.</summary>
    private const string Caption = "Caption";

    /// <summary>A heading produces document-level navigation advice only without an outline.</summary>
    [Test]
    public void HeadingAdviceDependsOnTheCatalog() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (tagged, heading, outline) =>
        {
            var tree = tagged ? "/StructTreeRoot << /K 4 0 R >>" : string.Empty;
            var bookmarks = outline ? "/Outlines << >>" : string.Empty;
            using var document = StructureDocuments.Open($"{tree} {bookmarks}", $"<< /Type /StructElem /S /{(heading ? "H1" : "P")} /K 0 >>");
            using var budget = FuzzInputs.Budget();
            var advice = BestPracticeScan.Check(document, budget.Token);
            return Array.Exists(advice, static row => row.Clause == "7.2" && row.ElementNumber == 0) == (tagged && heading && !outline);
        });

    /// <summary>Paragraph nesting is independent of whether the child tag may be empty.</summary>
    [Test]
    public void AdviceDistinguishesContentFromGrouping() =>
        Gen.Select(Gen.OneOf("P", "TD", "LI", "Span", "Div", "Document", "NonStruct", "Private", Caption), Gen.Bool, Gen.Bool).Sample(static (name, parent, empty) =>
        {
            var element = Element(name, parent ? Element("P", null) : null);
            if (!empty)
            {
                element.AddKid(new(PdfStructureKidKind.MarkedContent, null, 0, 0, default, default));
            }

            var advice = new List<PdfTagAdvice>();
            BestPracticeScan.CheckElement(element, advice);
            return advice.Exists(static row => row.Clause == "3.5") == (empty && name is "P" or Caption)
                && advice.Exists(static row => row.Clause == "4.2.1") == (parent && name == "P");
        });

    /// <summary>Marked content and non-item tags do not make the caption late; a preceding list item does.</summary>
    [Test]
    public void OnlyEarlierListItemsMakeCaptionsLate() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (earlier, intervening) =>
        {
            var list = Element("L", null);
            var caption = Element(Caption, list);
            var item = new PdfStructureKid(PdfStructureKidKind.Element, Element("LI", list), 0, -1, default, default);
            if (intervening)
            {
                list.AddKid(new(PdfStructureKidKind.MarkedContent, null, 0, 0, default, default));
                list.AddKid(new(PdfStructureKidKind.Element, Element("Span", list), 0, -1, default, default));
            }

            if (earlier)
            {
                list.AddKid(item);
            }

            list.AddKid(new(PdfStructureKidKind.Element, caption, 0, -1, default, default));
            list.AddKid(item);
            var advice = new List<PdfTagAdvice>();
            BestPracticeScan.CheckElement(caption, advice);
            var late = advice.Exists(static row => row.Clause == "4.2.5");
            advice.Clear();
            BestPracticeScan.CheckElement(Element(Caption, Element("L", null)), advice);
            return late == earlier && !advice.Exists(static row => row.Clause == "4.2.5");
        });

    /// <summary>Creates a resolved structure element with its original parent.</summary>
    /// <param name="type">The standard spelling.</param>
    /// <param name="parent">The containing element.</param>
    /// <returns>The element.</returns>
    private static PdfStructureElement Element(string type, PdfStructureElement? parent) =>
        new(new PdfDictionary(null), default, parent) { MappedType = type, RawType = type };
}
