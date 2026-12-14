// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks layer configuration names and group order independently of layer visibility.</summary>
public sealed class PdfAOptionalContentRulesFuzzTests
{
    /// <summary>Duplicate names count in every configuration that carries one. Missing names differ from empty names in PDF/A-4.</summary>
    [Test]
    public void EachConfigurationChecksItsOwnName() =>
        Gen.Select(Gen.OneOf(null, string.Empty, "A", "B"), Gen.OneOf(null, string.Empty, "A", "B"), Gen.Bool, Gen.Bool)
            .Sample(static (first, other, haveDefault, additional) =>
            {
                var defaults = haveDefault ? $"/D << /AS [] {NameEntry(first)} >>" : string.Empty;
                var configs = additional ? $"/Configs [false << {NameEntry(other)} >>]" : string.Empty;
                using var doc = StructureDocuments.Open($"/OCProperties << {defaults} {configs} >>");
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA4, budget.Token);
                PdfAOptionalContentRules.Check(context);
                var missing = (haveDefault && first is null ? 1 : 0) + (additional && other is null ? 1 : 0);
                var empty = (haveDefault && first is { Length: 0 } ? 1 : 0) + (additional && other is { Length: 0 } ? 1 : 0);
                const int both = 2;
                return (context.FailureOf(PdfARule.OptionalContentName)?.Count ?? 0) == missing + empty && (context.FailureOf(PdfARule.OptionalContentNamePdfA4)?.Count ?? 0) == missing
                    && (context.FailureOf(PdfARule.OptionalContentAutoState) is not null) == haveDefault
                    && (context.FailureOf(PdfARule.OptionalContentDuplicateName)?.Count ?? 0) == (first is not null && first == other && haveDefault && additional ? both : 0);
            });

    /// <summary>An order can group entries or refer back to itself. Only declared groups must appear.</summary>
    [Test]
    public void GroupsMayBeNestedInTheConfigurationOrder() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (declare, list, includeOrder) =>
        {
            using var doc = StructureDocuments.Open(
                $"/OCProperties << /D << {(includeOrder ? "/Order 4 0 R" : string.Empty)} >> /OCGs [true {(declare ? "5 0 R" : string.Empty)}] >>",
                $"[(group) [4 0 R 6 0 R {(list ? "5 0 R" : string.Empty)}]]",
                "<< /Type /OCG >>",
                "<< /Type /OCG >>");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
            PdfAOptionalContentRules.Check(context);
            return (context.FailureOf(PdfARule.OptionalContentOrder) is not null) == (includeOrder && declare && !list);
        });

    /// <summary>Formats an optional name without turning its absence into an empty string.</summary>
    /// <param name="name">The layer configuration name.</param>
    /// <returns>The dictionary entry.</returns>
    private static string NameEntry(string? name) => name is null ? string.Empty : $"/Name ({name})";
}
