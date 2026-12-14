// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the nearest explicit list numbering name, including names private to the document.</summary>
public sealed class ListNumberingReaderFuzzTests
{
    /// <summary>Each standard spelling resolves both on a list itself and on a list that inherits the attribute.</summary>
    [Test]
    public void EveryNumberingSchemeCanBeInherited() =>
        Gen.Bool.Sample(static inherited =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var parent = new PdfStructureElement(doc.Catalog, default, null);
            var child = new PdfStructureElement(doc.Catalog, default, parent);
            foreach (var scheme in Enum.GetValues<PdfListNumbering>())
            {
                (inherited ? parent : child).Attributes = PdfStructureAttributes.None with { ListNumbering = scheme.ToString() };
                if (ListNumberingReader.Read(child, budget.Token) != scheme)
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>A private or explicit None value stops inheritance; an absent value continues to the parent.</summary>
    [Test]
    public void NearestExplicitNameWins() =>
        Gen.Select(Gen.Enum<PdfListNumbering>(), Gen.Enum<PdfListNumbering>(), Gen.OneOf(string.Empty, "private", "standard")).Sample(static (outer, inner, mode) =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var parent = new PdfStructureElement(document.Catalog, default, null);
            var child = new PdfStructureElement(document.Catalog, default, parent);
            var name = mode == "standard" ? inner.ToString() : mode;
            var none = ListNumberingReader.Read(child, budget.Token);
            parent.Attributes = PdfStructureAttributes.None with { ListNumbering = outer.ToString() };
            child.Attributes = PdfStructureAttributes.None with { ListNumbering = name };
            var expected = mode switch
            {
                "private" => PdfListNumbering.None,
                "standard" => inner,
                _ => outer,
            };
            return none == PdfListNumbering.None && ListNumberingReader.Read(child, budget.Token) == expected;
        });
}
