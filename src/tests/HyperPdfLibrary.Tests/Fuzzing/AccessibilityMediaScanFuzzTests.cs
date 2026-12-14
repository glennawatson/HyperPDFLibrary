// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks alternative media data on screen annotations and nested media clip sections.</summary>
public sealed class AccessibilityMediaScanFuzzTests
{
    /// <summary>Only a located data dictionary needs a content type and a nonempty alternative array.</summary>
    /// <param name="action">The annotation's rendition action with its data placeholder.</param>
    /// <param name="hasData">Whether the action holds media clip data.</param>
    [Test]
    [Arguments("", false)]
    [Arguments("/A << >>", false)]
    [Arguments("/A << /R << >> >>", false)]
    [Arguments("/A << /R << /C << /S /MCS >> >> >>", false)]
    [Arguments("/A << /R << /C << /S /MCS /D DATA >> >> >>", true)]
    [Arguments("/A << /R << /C DATA >> >>", true)]
    public void AlternativesBelongToTheDataDictionary(string action, bool hasData) =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.OneOf(1, PdfUaClaim.Part2)).Sample((screen, contentType, alternative, part) =>
        {
            var subtype = screen ? "Screen" : "Text";
            var ct = contentType ? "/CT (audio/mpeg)" : string.Empty;
            var alt = alternative ? "/Alt [() (Clip)]" : "/Alt []";
            var rendition = action.Replace("DATA", $"<< {ct} {alt} >>", StringComparison.Ordinal);
            using var document = StructureDocuments.Open(string.Empty, $"<< /Subtype /{subtype} {rendition} >>");
            var pools = new ScratchPools();
            var findings = AccessibilityFindingCollection.Rent(pools);
            const int annotation = 4;
            AccessibilityMediaScan.Check(document.Objects.Names, StructureDocuments.Dictionary(document, annotation), part, findings, 0);
            var reported = findings.Findings.Exists(static row => row.Code == PdfAccessibilityCode.MediaClipNoAlternative && row.PageIndex == 0);
            AccessibilityFindingCollection.Release(pools, findings);
            return reported == (part == PdfUaClaim.Part1 && screen && hasData && !(contentType && alternative));
        });
}
