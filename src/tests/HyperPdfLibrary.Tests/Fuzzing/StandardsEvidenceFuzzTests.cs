// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that optional WTPDF evidence can fail only a matching clause at its own or a higher profile.</summary>
public sealed class StandardsEvidenceFuzzTests
{
    /// <summary>The reuse and accessibility levels differ on a 3D annotation without contents.</summary>
    [Test]
    public void MissingContentsOnlyFailsTheAccessibilityClause() =>
        Gen.Select(Gen.Bool, Gen.Enum<PdfWtpdfProfile>(), Gen.Bool).Sample(static (described, level, matches) =>
        {
            using var document = StructureDocuments.OpenPage("/Lang (en)", $"/Tabs /S /Annots [<< /Subtype /3D {(described ? "/Contents (view)" : string.Empty)} >>]");
            using var budget = FuzzInputs.Budget();
            using var evidence = new StandardsEvidence(document, level, budget.Token);
            var link = new StandardsRuleLink("WTPDF", ["annotation"], [matches ? "8.9.2.4.19" : "absent"]);
            return evidence.Fails(link) == (!described && matches && level == PdfWtpdfProfile.Accessibility);
        });
}
