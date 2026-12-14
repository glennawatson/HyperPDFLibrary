// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the public identification value, including its original four-argument constructor.</summary>
public sealed class PdfUaClaimFuzzTests
{
    /// <summary>The convenience constructor has no amendment or corrigendum, and only parts 1 and 2 constitute a recognised claim.</summary>
    [Test]
    public void PartsAndOptionalFieldsRoundTrip() =>
        Gen.Select(Gen.OneOf<int?>(null, -1, 0, 1, PdfUaClaim.Part2), Gen.Bool, Gen.Bool).Sample(static (part, revision, modern) =>
        {
            var rev = revision ? "2024" : null;
            var version = modern ? "2.0" : "1.7";
            var shortClaim = new PdfUaClaim(part, rev, version, modern);
            var longClaim = new PdfUaClaim(part, rev, version, modern, "amd", "corr");
            return shortClaim == (longClaim with { Amendment = null, Corrigendum = null }) && longClaim.Part == part && longClaim.Revision == rev && longClaim.PdfVersion == version
                && longClaim.UsesPdf20Namespaces == modern && longClaim.Amendment == "amd" && longClaim.Corrigendum == "corr" && shortClaim.IsClaimed == (part is 1 or PdfUaClaim.Part2);
        });
}
