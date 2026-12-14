// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the independent structure tree, marked document and embedded-file entries of a catalog.</summary>
public sealed class PdfACatalogStructureRulesFuzzTests
{
    /// <summary>A marked document may lack a structure tree, and the name tree may contain alternate presentations without embedded files.</summary>
    [Test]
    public void CatalogRulesDoNotInferOneEntryFromAnother() =>
        Gen.Select(Gen.Bool, Gen.OneOf("true", "false", "1"), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (tree, marked, embedded, alternate, lang) =>
        {
            var names = $"/Names << {(embedded ? "/EmbeddedFiles << >>" : string.Empty)} {(alternate ? "/AlternatePresentations << >>" : string.Empty)} >>";
            using var doc = StructureDocuments.Open(
                $"/MarkInfo << /Marked {marked} >> {names} {(lang ? "/Lang (en)" : string.Empty)} {(tree ? "/StructTreeRoot << /K [<< /S /P /Lang (en) >> << /S /Span >>] >>" : string.Empty)}");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2A, budget.Token);
            PdfACatalogStructureRules.Check(context);
            return (context.FailureOf(PdfARule.StructureTreeRoot) is null) == tree && (context.FailureOf(PdfARule.MarkInfoMarked) is null) == (marked == "true")
                && (context.FailureOf(PdfARule.EmbeddedFilesRequired) is null) == embedded && (context.FailureOf(PdfARule.AlternatePresentations) is not null) == alternate;
        });
}
