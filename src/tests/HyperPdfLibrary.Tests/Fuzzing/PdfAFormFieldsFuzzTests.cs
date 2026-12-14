// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the distinction between child fields and widget annotations.</summary>
public sealed class PdfAFormFieldsFuzzTests
{
    /// <summary>Root entries need no name. Only named child fields are visited, and duplicate references keep their first position.</summary>
    [Test]
    public void UnnamedChildrenDoNotExtendTheFieldList() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (named, duplicate) =>
        {
            using var doc = StructureDocuments.Open($"/AcroForm << /Fields [null 4 0 R {(duplicate ? "4 0 R" : string.Empty)}] >>", "<< /Kids [null 5 0 R] >>", named ? "<< /T (child) >>" : "<< >>");
            using var budget = FuzzInputs.Budget();
            var fields = PdfAFormFields.Read(new(doc, PdfALevel.PdfA2B, budget.Token));
            return fields.Count == (named ? 1 + 1 : 1) && fields[0].ContainsKey(KnownName.Kids) && (!named || fields[^1].GetText(KnownName.T) == "child");
        });
}
