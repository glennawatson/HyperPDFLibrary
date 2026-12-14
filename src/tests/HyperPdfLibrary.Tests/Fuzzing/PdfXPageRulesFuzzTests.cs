// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF/X page geometry and annotation restrictions independently of the document claim.</summary>
public sealed class PdfXPageRulesFuzzTests
{
    /// <summary>The trim and art boxes used as the reference area.</summary>
    private const string Area = "[1 1 9 9]";

    /// <summary>A bleed box must enclose every trim edge. Page box exclusivity is a separate finding.</summary>
    [Test]
    public void BleedMustEncloseEveryEdge() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.OneOf(string.Empty, "true", Area, "[2 1 9 9]", "[1 2 9 9]", "[1 1 8 9]", "[1 1 9 8]")).Sample(static (trim, art, bleed) =>
        {
            var area = $"{(trim ? $"/TrimBox {Area}" : string.Empty)} {(art ? $"/ArtBox {Area}" : string.Empty)}";
            var entry = bleed.Length == 0 ? string.Empty : $"/BleedBox {bleed}";
            using var doc = StructureDocuments.OpenPage(string.Empty, $"{area} {entry}");
            using var budget = FuzzInputs.Budget();
            List<PdfXFinding> findings = [];
            PdfXPageRules.Check(doc, findings, budget.Token);
            var enclosed = bleed.Length == 0 || bleed == Area || (bleed != "true" && !trim && !art);
            return findings.Single(static f => f.Rule == "BleedBox").Passed == enclosed && findings.Single(static f => f.Rule == "PageBoxes").Passed == (trim != art);
        });

    /// <summary>Each prohibited annotation contributes a separate failure; direct non-annotations and printable annotations do not.</summary>
    [Test]
    public void ProhibitedAnnotationsAreNotCountedAsPassing() =>
        Gen.OneOf("Widget", "Sound", "Movie", "Screen", "3D", "RichMedia", "FileAttachment", "Link", "Text").Array[0, FuzzInputs.MaximumTokens].Sample(static types =>
        {
            var entries = string.Join(' ', types.Select(static t => $"<< /Subtype /{t} >>"));
            using var doc = StructureDocuments.OpenPage(string.Empty, $"/Annots [false {entries}]");
            using var budget = FuzzInputs.Budget();
            List<PdfXFinding> findings = [];
            PdfXPageRules.Check(doc, findings, budget.Token);
            var expected = types.Count(static t => t is not ("Link" or "Text"));
            return findings.Count(static f => f.Rule == "Annotations" && !f.Passed) == expected
                && findings.Count(static f => f.Rule == "Annotations" && f.Passed) == (expected == 0 ? 1 : 0);
        });
}
