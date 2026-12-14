// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF/A's byte-level name rules separately from its decoded font-name and replacement-text rules.</summary>
public sealed class PdfATextNameRulesFuzzTests
{
    /// <summary>Used font names follow the reference reader's decoded Latin-1 test, not a raw UTF-8 validity check.</summary>
    [Test]
    public void UsedFontsTreatLatinOneDifferentlyFromInvalidBytes() =>
        Gen.OneOf("Alpha", "#C3#A9", "#FF", "#C4#80", "#C2#80", "#C3#BF").Sample(static name =>
        {
            using var doc = StructureDocuments.Open($"/BaseFont /{name}");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
            var walk = new PdfATextWalkState(context);
            walk.Used.Add(new(doc.Catalog, PdfAFontKind.Type1, null));
            PdfATextNameRules.Check(context, walk);
            return (context.FailureOf(PdfARule.NameUtf8) is not null) == (name is "#C3#A9" or "#C2#80" or "#C3#BF");
        });

    /// <summary>The same invalid byte is counted in a colourant, a DeviceN list and a role map. Only string replacement text is checked.</summary>
    [Test]
    public void ResourceNamesAndStructureTextUseDifferentRules() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (valid, privateText, actual) =>
        {
            var spelling = valid ? "Spot" : "#FF";
            var roles = $"/StructTreeRoot << /K 4 0 R /RoleMap << /Role /{spelling} /Ignored 1 >> >>";
            var colours = $"/ColorSpace << /One [/Separation /{spelling}] /Many [/DeviceN [/{spelling} false]] /Other [] /Ignored true >>";
            const string fonts = "/Font << /Missing false /Other << /Subtype /Image >> /Composite << /Subtype /Type0 >> >>";
            var replacement = !actual ? "1" : privateText switch { true => "<FEFFE000>", false => "(OK)" };
            using var doc = StructureDocuments.Open($"{roles} {colours} {fonts}", $"<< /Type /StructElem /S /P /ActualText {replacement} >>");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA4, budget.Token);
            var walk = new PdfATextWalkState(context);
            walk.AddResources(doc.Catalog);
            PdfATextNameRules.Check(context, walk);
            const int badNames = 3;
            return (context.FailureOf(PdfARule.NameUtf8)?.Count ?? 0) == (valid ? 0 : badNames)
                && (context.FailureOf(PdfARule.ActualTextPrivateUse) is not null) == (actual && privateText);
        });
}
