// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how PDF/A resolves structure tags through a role map, including cycles in the children and the map.</summary>
public sealed class PdfAStructureElementRulesFuzzTests
{
    /// <summary>A structure leaf with a marked-content integer or an empty array has no further elements to validate.</summary>
    [Test]
    public void EmptyAndNumericKidsAreLeaves() =>
        Gen.Bool.Sample(static empty =>
        {
            using var doc = StructureDocuments.Open($"/StructTreeRoot << /K << /S /P /K {(empty ? "[]" : "0")} >> >>");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2A, budget.Token);
            PdfAStructureElementRules.Check(context);
            return context.FailureOf(PdfARule.StructureStandardType) is null;
        });

    /// <summary>PDF/A-1 stops at the first standard tag. Later versions also judge an unresolved mapping of a standard tag.</summary>
    [Test]
    public void ElementAndRoleCyclesAreIndependent() =>
        Gen.Select(
            Gen.OneOf("P", "Ruby", "Local", string.Empty),
            Gen.OneOf("none", "self", "cycle", "terminal", "standard"),
            Gen.OneOf(PdfALevel.PdfA1A, PdfALevel.PdfA2A, PdfALevel.PdfA4),
            Gen.Bool)
        .Sample(static (tag, mapping, level, array) =>
        {
            var entries = mapping switch
            {
                "none" => "null",
                "self" => $"<< /{tag} /{tag} >>",
                "cycle" => $"<< /{tag} /Other /Other /{tag} >>",
                "terminal" => $"<< /{tag} /Other /Other true >>",
                _ => $"<< /{tag} /Other /Other /Div >>",
            };
            var element = tag.Length == 0 ? string.Empty : $"/S /{tag}";
            using var doc = StructureDocuments.Open(
                $"/StructTreeRoot << /K {(array ? "[null 4 0 R 5 0 R]" : "4 0 R")} /RoleMap {entries} >>",
                $"<< {element} /K 4 0 R >>",
                "<< /Type /OBJR >>");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, level, budget.Token);
            PdfAStructureElementRules.Check(context);
            var standard = tag == "P" || (tag == "Ruby" && level != PdfALevel.PdfA1A);
            var resolved = mapping == "standard" || (standard && (level == PdfALevel.PdfA1A || mapping is "none" or "self"));
            var checkedType = level != PdfALevel.PdfA4;
            var circular = mapping is "cycle" or "self";
            return (context.FailureOf(PdfARule.StructureCircularMapping) is not null) == (checkedType && tag.Length > 0 && !resolved && circular)
                && (context.FailureOf(PdfARule.StructureRemappedStandardType) is not null) == (checkedType && standard && !resolved)
                && (context.FailureOf(PdfARule.StructureStandardType) is not null) == (checkedType && (tag.Length == 0 || (!resolved && !circular && !standard)));
        });
}
