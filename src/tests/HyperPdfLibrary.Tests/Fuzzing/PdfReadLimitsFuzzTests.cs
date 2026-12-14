// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the public traversal limits against the limits the reader uses.</summary>
public sealed class PdfReadLimitsFuzzTests
{
    /// <summary>Client code applying the published limits stops at the same depths as the reader.</summary>
    [Test]
    public void PublicLimitsMatchReader() =>
        Gen.OneOf(Gen.Int, Gen.OneOf(PdfLimits.MaxNesting, PdfLimits.MaxPageTreeDepth, PdfLimits.MaxReferenceChain, PdfLimits.MaxDrawDepth))
            .Sample(static depth =>
                (depth < PdfReadLimits.MaxNesting) == (depth < PdfLimits.MaxNesting)
                && (depth < PdfReadLimits.MaxPageTreeDepth) == (depth < PdfLimits.MaxPageTreeDepth)
                && (depth < PdfReadLimits.MaxReferenceChain) == (depth < PdfLimits.MaxReferenceChain)
                && (depth < PdfReadLimits.MaxDrawDepth) == (depth < PdfLimits.MaxDrawDepth));
}
