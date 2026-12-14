// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the relationship between catalog metadata and another object's metadata.</summary>
public sealed class PdfAMetadataRulesFuzzTests
{
    /// <summary>A broken catalog packet prevents reading a secondary packet, even when the catalog's stream has no metadata type.</summary>
    [Test]
    public void ASecondaryPacketRequiresAReadableCatalogPacket() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (broken, typed, schemas, early) =>
        {
            const string proper = "/Type /Metadata /Subtype /XML";
            var extension = schemas ? "<e:schemas><rdf:Bag/></e:schemas>" : string.Empty;
            var other = $"<rdf:RDF xmlns:rdf='{PdfAXmpNames.Rdf}' xmlns:e='{PdfAXmpNames.PdfAExtension}'><rdf:Description>{extension}</rdf:Description></rdf:RDF>";
            var catalog = MiniPdf.Stream(typed ? proper : string.Empty, broken ? "<" : "<catalog/>");
            using var doc = StructureDocuments.Open("/Metadata 4 0 R", catalog, MiniPdf.Stream(proper, other), "<< /Metadata 5 0 R >>");
            using var budget = FuzzInputs.Budget();
            var context = new PdfAValidationContext(doc, early ? PdfALevel.PdfA1B : PdfALevel.PdfA2B, budget.Token);
            PdfAMetadataRules.Check(context);
            var failures = context.FailureOf(PdfARule.XmpSerialization)?.Count ?? 0;
            return failures == (broken ? (typed ? 1 : 0) + (early ? 0 : 1) : 0);
        });
}
