// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which form entries survive when XFA data and a request to redraw the form occur together.</summary>
public sealed class PdfAConversionFormsFuzzTests
{
    /// <summary>Removing XFA requires a fallback field. Clearing NeedAppearances requires an appearance for every widget.</summary>
    [Test]
    public void RemovingXfaDoesNotHideAnUndrawnField() =>
        Gen.Select(Gen.OneOf("null", "[]", "[4 0 R]"), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (fields, draw, appearance, xfa) =>
        {
            using var doc = StructureDocuments.OpenPage(
                $"/AcroForm << /Fields {fields} {(xfa ? "/XFA (data)" : string.Empty)} /NeedAppearances {(draw ? "true" : "false")} >>",
                "/Annots [false << /Subtype /Link >> 4 0 R]",
                $"<< /Subtype /Widget /FT /Tx /Rect [0 0 40 20] {(appearance ? "/AP << /N 0 >>" : string.Empty)} >>");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
            var removed = xfa && fields == "[4 0 R]";
            var changed = PdfAConversionForms.Apply(session, doc.Catalog);
            return changed == (draw || removed) && doc.Catalog.GetDictionary(KnownName.AcroForm)!.ContainsKey(KnownName.XFA) == (xfa && !removed)
                && session.GetProblems().Length == (xfa && !removed ? 1 : 0) + (draw && !appearance ? 1 : 0);
        });

    /// <summary>Text fields can be regenerated. A signature field with no appearance cannot be drawn as text.</summary>
    [Test]
    public void RegeneratingAnAppearanceRespectsTheFieldType() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (text, saved) =>
        {
            using var doc = StructureDocuments.OpenPage(
                "/AcroForm << /Fields [4 0 R] /NeedAppearances true /DA (/Helv 12 Tf) /DR << /Font << /Helv << /Subtype /Type1 /BaseFont /Helvetica >> >> >> >>",
                "/Annots [4 0 R]",
                $"<< /Type /Annot /Subtype /Widget /FT /{(text ? "Tx" : "Sig")} /T (field) /V (value) /Rect [0 0 40 20] {(saved ? "/AP << /N 0 >>" : string.Empty)} >>");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
            PdfAConversionForms.DrawAppearances(session);
            return session.GetChanges().Length == (text ? 1 : 0);
        });
}
