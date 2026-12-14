// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how field edits report success and refusal.</summary>
public sealed class PdfFieldChangeResultFuzzTests
{
    /// <summary>A refusal uses its supplied reason, or the default message when none was supplied.</summary>
    [Test]
    public void ThrowIfRefusedPreservesTheReason() =>
        Gen.String.Sample(static label =>
        {
            var successful = PdfFieldChangeResult.Done;
            var refused = PdfFieldChangeResult.Refused(label);
            var missingReason = new PdfFieldChangeResult(false, null);
            return ReferenceEquals(successful.ThrowIfRefused(), successful) && successful.Applied && !refused.Applied
                && Assert.Throws<InvalidOperationException>(() => refused.ThrowIfRefused()).Message == label
                && Assert.Throws<InvalidOperationException>(() => missingReason.ThrowIfRefused()).Message == "The field change was refused.";
        });
}
