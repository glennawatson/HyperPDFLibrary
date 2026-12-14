// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Metadata;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks malformed ISO/TS 32005 declarations without confusing unrelated standards with this claim.</summary>
public sealed class AccessibilityIso32005ClaimFuzzTests
{
    /// <summary>Every malformed address is counted separately; an exact declaration, unrelated address or missing value is not.</summary>
    [Test]
    public void OnlyMalformedClaimsAreReported() =>
        Gen.Select(Gen.Bool, Gen.OneOf(null, "other", AccessibilityIso32005Claim.Uri, "ISO32005", "urn:iso32005").Array[0, FuzzInputs.MaximumTokens]).Sample(static (present, addresses) =>
        {
            var metadata = XmpMetadata.Empty with { Declarations = [.. addresses.Select(static address => new PdfDeclaration(address, []))] };
            var pools = new ScratchPools();
            var findings = AccessibilityFindingCollection.Rent(pools);
            AccessibilityIso32005Claim.Run(present ? metadata : null, findings);
            var expected = present ? addresses.Count(static address => address is "ISO32005" or "urn:iso32005") : 0;
            var actual = findings.Counts[(int)PdfAccessibilityCode.Iso32005ClaimMalformed];
            AccessibilityFindingCollection.Release(pools, findings);
            return actual == expected;
        });
}
