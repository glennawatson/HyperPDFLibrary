// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks containment, occurrence and namespace findings from the same tree.</summary>
public sealed class AccessibilityContainmentScanFuzzTests
{
    /// <summary>The table child whose permitted occurrence is zero or one.</summary>
    private const string Caption = "Caption";

    /// <summary>Every caption after the first one has its own occurrence finding.</summary>
    [Test]
    public void EachAdditionalCaptionProducesAFinding() =>
        Gen.Bool.Sample(static modern =>
        {
            var entry = modern ? "/NS 7 0 R" : string.Empty;
            var caption = $"<< /Type /StructElem /S /Caption {entry} /P 4 0 R >>";
            using var document = StructureDocuments.Open(
                "/StructTreeRoot << /K 4 0 R /Namespaces [7 0 R] >>",
                "<< /Type /StructElem /S /Table /NS 7 0 R /K [5 0 R 6 0 R] >>",
                caption,
                caption,
                $"<< /Type /Namespace /NS ({PdfStructureTypes.Pdf20Namespace}) >>");
            using var budget = FuzzInputs.Budget();
            var pools = new ScratchPools();
            var findings = AccessibilityFindingCollection.Rent(pools);
            AccessibilityContainmentScan.Run(PdfStructureTree.Load(document), findings, budget.Token);
            var count = findings.Counts[(int)PdfAccessibilityCode.StructureOccurrenceViolation];
            AccessibilityFindingCollection.Release(pools, findings);
            return count == 1;
        });

    /// <summary>A table may hold one caption. A paragraph is not a table child. Both rules apply only in a tree using PDF 2.0 types.</summary>
    [Test]
    public void ChildCountsAndNamespacesAreIndependent() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.OneOf(Caption, "P", "UnknownType", "Aside", "Art", "Mapped"), Gen.Bool).Sample(
            static (active, modern, type, repeat) =>
            {
                var modernEntry = active ? "/NS 7 0 R" : string.Empty;
                var entry = modern ? modernEntry : string.Empty;
                var child = $"<< /Type /StructElem /S /{type} {entry} /P 4 0 R /K 0 >>";
                using var doc = StructureDocuments.Open(
                    "/StructTreeRoot << /K 4 0 R /Namespaces [7 0 R] /RoleMap << /Mapped /P >> >>",
                    $"<< /Type /StructElem /S /Table {modernEntry} /K [0 5 0 R {(repeat ? "6 0 R" : string.Empty)}] >>",
                    child,
                    child,
                    $"<< /Type /Namespace /NS ({PdfStructureTypes.Pdf20Namespace}) >>");
                using var budget = FuzzInputs.Budget();
                var pools = new ScratchPools();
                var findings = AccessibilityFindingCollection.Rent(pools);
                AccessibilityContainmentScan.Run(PdfStructureTree.Load(doc), findings, budget.Token);
                var occurrence = findings.Counts[(int)PdfAccessibilityCode.StructureOccurrenceViolation];
                var containment = findings.Counts[(int)PdfAccessibilityCode.StructureContainmentViolation];
                var undeclared = findings.Counts[(int)PdfAccessibilityCode.Pdf20TypeWithoutNamespace];
                AccessibilityFindingCollection.Release(pools, findings);
                var copies = 1 + (repeat ? 1 : 0);
                return occurrence == (active && repeat && type == Caption ? 1 : 0) && undeclared == (active && !modern && type == "Aside" ? copies : 0)
                    && (type is not (Caption or "P") || containment == (active && type == "P" ? copies : 0));
            },
            iter: FuzzInputs.CombinedCases);
}
