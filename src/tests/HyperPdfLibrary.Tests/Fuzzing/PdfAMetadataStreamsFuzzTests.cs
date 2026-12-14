// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which document metadata streams are visited and how repeated streams are counted.</summary>
public sealed class PdfAMetadataStreamsFuzzTests
{
    /// <summary>An XML document with no child elements.</summary>
    private const string EmptyRoot = "<root/>";

    /// <summary>The additional metadata walker does not descend into a dictionary beyond its recursion limit.</summary>
    [Test]
    public void DeepMetadataDoesNotEscapeTheNestingLimit() =>
        Gen.Bool.Sample(static nested =>
        {
            using var doc = StructureDocuments.Open("/K << /Metadata 4 0 R >>", MiniPdf.Stream("/Type /Metadata /Subtype /XML", EmptyRoot));
            var value = doc.Catalog.Get(KnownName.K);
            var root = nested ? PdfValue.FromArray(new(doc.Objects, [value])) : value;
            List<PdfAMetadataStream> found = [];
            PdfAMetadataStreams.Visit(doc.Objects, root, 1, found, [], PdfLimits.MaxNesting - 1);
            return found.Count == (nested ? 0 : 1);
        });

    /// <summary>The catalog is not an additional stream. A stream on two other dictionaries counts once only when it is typed as XML metadata.</summary>
    [Test]
    public void AdditionalPacketsAreTypedAndDeduplicated() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (rightType, xml, shared, malformedMain) =>
        {
            const string flags = "/Type /Metadata /Subtype /XML";
            var metadata = shared ? "4 0 R" : "5 0 R";
            using var doc = StructureDocuments.Open(
                "/Metadata 4 0 R",
                MiniPdf.Stream(flags, malformedMain ? "invalid" : EmptyRoot),
                MiniPdf.Stream($"/Type /{(rightType ? "Metadata" : "Other")} /Subtype /{(xml ? "XML" : "Other")}", EmptyRoot),
                $"[<< /Metadata {metadata} >> << /Metadata {metadata} >>]");
            using var budget = FuzzInputs.Budget();
            var main = PdfAMetadataStreams.Main(doc);
            var others = PdfAMetadataStreams.Others(doc, main, budget.Token);
            var context = new PdfAValidationContext(doc, PdfALevel.PdfA2B, budget.Token);
            PdfAMetadataRules.Check(context);
            return ReferenceEquals(main, PdfAMetadataStreams.Catalog(doc)) && (others.Count == 1) == (!shared && rightType && xml)
                && (others.Count == 0 || (others[0].Context == "object 6" && !ReferenceEquals(others[0].Stream, main)))
                && (context.FailureOf(PdfARule.XmpSerialization) is not null) == malformedMain;
        });
}
