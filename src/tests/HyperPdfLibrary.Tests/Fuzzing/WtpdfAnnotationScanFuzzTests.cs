// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Well-Tagged PDF requirements for page annotations and their descriptions.</summary>
public sealed class WtpdfAnnotationScanFuzzTests
{
    /// <summary>The first marked-up description.</summary>
    private const string Description = "(note)";

    /// <summary>The subtype decides whether contents, a name, or a related file specification is required.</summary>
    /// <param name="subtype">The annotation type.</param>
    /// <param name="clause">The clause it can violate.</param>
    [Test]
    [Arguments("Sound", "8.9.2.4")]
    [Arguments("Movie", "8.9.2.4")]
    [Arguments("TrapNet", "8.9.2.4")]
    [Arguments("Ink", "8.9.2.4.8")]
    [Arguments("Stamp", "8.9.2.4.7")]
    [Arguments("Screen", "8.9.2.4.12")]
    [Arguments("RichMedia", "8.9.2.4.19")]
    [Arguments("3D", "8.9.2.4.19")]
    [Arguments("FileAttachment", "8.9.2.4.10")]
    [Arguments("Widget", null)]
    public void RequiredEntryDependsOnSubtype(string subtype, string? clause) =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.OneOf("null", "<< >>", "<< /AFRelationship /Data >>")).Sample((contents, named, specification) =>
        {
            var fields = $"/Subtype /{subtype} /Name {(named ? "/Mark" : "null")} /Contents {(contents ? Description : "null")} /FS {specification}";
            using var document = StructureDocuments.OpenPage("/Lang (en)", $"/Tabs /S /Annots [null << {fields} >>]");
            using var budget = FuzzInputs.Budget();
            List<PdfWtpdfFinding> findings = [];
            WtpdfAnnotationScan.Run(document, findings, budget.Token);
            var needed = subtype switch
            {
                "Sound" or "Movie" or "TrapNet" => true,
                "Stamp" => !contents && !named,
                "FileAttachment" => specification == "<< >>",
                "Widget" => false,
                _ => !contents,
            };
            return needed ? findings is [var finding] && finding.Clause == clause : findings.Count == 0;
        });

    /// <summary>Rich text, tab order, XFA and catalog language produce independent findings.</summary>
    [Test]
    public void MarkupAndCatalogRulesAreIndependent() =>
        Gen.Select(Gen.OneOf(string.Empty, "/AcroForm << >>", "/AcroForm << /XFA true >>"), Gen.OneOf("S", "A", "W", "R"), Gen.Bool, Gen.Bool)
            .Sample(static (form, tabs, language, annotated) =>
            {
                var catalog = $"{form} {(language ? "/Lang (en)" : string.Empty)}";
                var annotations = annotated ? "[<< /Subtype /Text /RC (styled) /Contents (plain) >> << /Subtype /Link /RC (a) /Contents (b) >> << /Subtype /Text /RC (a) /Contents (a) >>]" : "[]";
                using var document = StructureDocuments.OpenPage(catalog, $"/Tabs /{tabs} /Annots {annotations}");
                using var budget = FuzzInputs.Budget();
                List<PdfWtpdfFinding> findings = [];
                WtpdfAnnotationScan.Run(document, findings, budget.Token);
                return findings.Count(static f => f.Clause == "8.9.2.3") == (annotated ? 1 : 0)
                    && findings.Exists(static f => f.Clause == "8.4.4") == !language
                    && findings.Exists(static f => f.Clause == "8.10.1") == form.Contains("/XFA", StringComparison.Ordinal)
                    && findings.Exists(static f => f.Clause == "8.9.3.3") == (annotated && tabs == "R");
            });
}
