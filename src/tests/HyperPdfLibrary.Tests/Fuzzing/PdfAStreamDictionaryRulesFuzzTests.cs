// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the filters paired with each parameter shape by the reference PDF/A reader.</summary>
public sealed class PdfAStreamDictionaryRulesFuzzTests
{
    /// <summary>A Crypt filter with a parameter dictionary must name Identity. A filter list with parameters checks only the first filter.</summary>
    [Test]
    public void FilterParametersSelectWhichRulesAreChecked() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("/Crypt", "[/Crypt]", "[/Crypt /LZWDecode]", "[false /LZWDecode]", "[false]")),
            Gen.Const(shape.Pick("null", "[]", "[<< /Name /Identity >>]", "[<< /Name /Custom >>]", "<< >>"))))
            .Sample(static (filter, parameters) =>
            {
                using var doc = StructureDocuments.Open($"/Filter {filter} /DecodeParms {parameters}");
                using var budget = FuzzInputs.Budget();
                var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
                var findings = new PdfAObjectFindings();
                PdfAStreamDictionaryRules.Check(new(doc.Catalog, []), findings);
                findings.Commit(context, null);
                var multiple = filter.Contains(' ');
                var lzw = multiple && parameters == "null";
                var badCrypt = filter.Contains("/Crypt", StringComparison.Ordinal) && (parameters.Contains("/Custom", StringComparison.Ordinal) || (!multiple && parameters == "<< >>"));
                return (context.FailureOf(PdfARule.FilterAllowed)?.Count ?? 0) == (lzw ? 1 : 0) + (badCrypt ? 1 : 0)
                    && (context.FailureOf(PdfARule.FilterLzwForbidden) is not null) == lzw;
            });

    /// <summary>External files, named external filters and external parameters are separate reasons to reject a stream.</summary>
    [Test]
    public void ExternalEntriesDoNotDependOnTheMainFilter() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(
                "/F (part)",
                "/FFilter /FlateDecode",
                "/FFilter [/FlateDecode]",
                "/FDecodeParms << >>",
                "/FFilter []",
                string.Empty)),
            Gen.Const(shape.Flag()))).Sample(static (entries, owned) =>
        {
            using var doc = StructureDocuments.Open(entries);
            var findings = new PdfAObjectFindings();
            PdfAStreamDictionaryRules.Check(new(doc.Catalog, []), findings);
            var parameters = new PdfDictionary(owned ? doc.Objects : null);
            parameters.Set(KnownName.Name, PdfValue.FromName(doc.Objects.Names.Intern("Identity"u8)));
            PdfAStreamDictionaryRules.CheckFilter(KnownName.Crypt, PdfValue.FromDictionary(parameters), findings);
            return findings.Count == (entries.Length > 0 && entries != "/FFilter []" ? 1 : 0) + (owned ? 0 : 1);
        });
}
