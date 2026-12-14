// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Robustness;

/// <summary>Tests that the public read limits report the limits the reader enforces.</summary>
public sealed class PdfReadLimitsTests
{
    /// <summary>Each public limit is the limit the reader uses.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LimitsMatchTheReader()
    {
        await Assert.That(PdfReadLimits.MaxNesting).IsEqualTo(PdfLimits.MaxNesting);
        await Assert.That(PdfReadLimits.MaxPageTreeDepth).IsEqualTo(PdfLimits.MaxPageTreeDepth);
        await Assert.That(PdfReadLimits.MaxReferenceChain).IsEqualTo(PdfLimits.MaxReferenceChain);
        await Assert.That(PdfReadLimits.MaxDrawDepth).IsEqualTo(PdfLimits.MaxDrawDepth);
    }
}
