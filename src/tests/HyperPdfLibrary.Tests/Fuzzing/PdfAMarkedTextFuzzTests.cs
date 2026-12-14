// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks nested marked content and named property lists with and without a page fallback.</summary>
public sealed class PdfAMarkedTextFuzzTests
{
    /// <summary>Missing resources.</summary>
    private const string Absent = "none";

    /// <summary>Resources without a property dictionary.</summary>
    private const string EmptyResources = "empty";

    /// <summary>The form property definition.</summary>
    private const string Local = "own";

    /// <summary>The page property definition.</summary>
    private const string Page = "page";

    /// <summary>An MCID can inherit replacement text from a parent-tree entry only when the page supplies its parent-tree key.</summary>
    [Test]
    public void MarkedContentInheritsItsStructureElementsText() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (hasKey, hasText) =>
        {
            using var doc = StructureDocuments.Open($"/StructTreeRoot << /ParentTree << /Nums [0 [<< {(hasText ? "/ActualText (text)" : string.Empty)} >>]] >> >>");
            using var budget = FuzzInputs.Budget();
            var state = new PdfATextWalkState(new(doc, PdfALevel.PdfA2U, budget.Token));
            var frame = new PdfATextFrame(null, default, hasKey ? 0 : -1);
            Span<ContentOperand> operands = stackalloc ContentOperand[ContentReader.OperandSlots];
            var reader = new ContentReader("/Span << /MCID 0 >> BDC"u8, doc.Objects.Names, operands);
            return reader.Next(out var op) && PdfAMarkedText.Apply(state, frame, ref reader, op) && frame.HasActualText == (hasKey && hasText);
        });

    /// <summary>Marked sequences inherit ActualText. A form's own property dictionary wins over page resources when both define the same name.</summary>
    [Test]
    public void NestedSequencesRestoreTheOuterProperties() =>
        Gen.Select(Gen.OneOf(Absent, EmptyResources, Local), Gen.OneOf(Absent, EmptyResources, Page), Gen.Bool, Gen.Bool).Sample(static (local, page, invalidOperand, outer) =>
        {
            using var doc = StructureDocuments.Open("/K << /Properties << /P << /MCID 1 /ActualText <FEFFE000> >> >> >> /Resources << /Properties << /P << /MCID 0 >> >> >>");
            using var budget = FuzzInputs.Budget();
            var state = new PdfATextWalkState(new(doc, PdfALevel.PdfA2U, budget.Token))
            {
                PageResources = page switch { Absent => null, EmptyResources => doc.Catalog.GetDictionary(KnownName.Pages), _ => doc.Catalog.GetDictionary(KnownName.K) },
            };
            var resources = local switch { Absent => null, EmptyResources => doc.Catalog.GetDictionary(KnownName.Pages), _ => doc.Catalog.GetDictionary(KnownName.Resources) };
            var frame = new PdfATextFrame(resources, default, -1);
            var source = $"{(outer ? "/Span << /ActualText (outside) >> BDC" : "/Span BMC")} /P {(invalidOperand ? "1" : "/P")} BDC /Span BMC";
            Span<ContentOperand> operands = stackalloc ContentOperand[ContentReader.OperandSlots];
            var reader = new ContentReader(Encoding.ASCII.GetBytes(source), doc.Objects.Names, operands);
            while (reader.Next(out var op))
            {
                _ = PdfAMarkedText.Apply(state, frame, ref reader, op);
            }

            var privateUse = !invalidOperand && local != Local && page == Page;
            var ownMcid = !invalidOperand && local == Local ? 0 : -1;
            return frame.HasActualText == (outer || privateUse) && state.PrivateUseActualText == privateUse && frame.Mcid == (privateUse ? 1 : ownMcid);
        });
}
