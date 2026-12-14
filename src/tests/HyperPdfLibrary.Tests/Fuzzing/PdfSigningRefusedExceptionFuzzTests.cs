// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a caller can inspect all reasons why a signature was refused.</summary>
public sealed class PdfSigningRefusedExceptionFuzzTests
{
    /// <summary>Individual reasons retain order, even when they contain spaces. A supplied cause is preserved.</summary>
    [Test]
    public void ReasonsAreNotSplitOrDiscarded() =>
        Gen.Select(Gen.String, Gen.String, Gen.Bool).Sample(static (first, second, empty) =>
        {
            string[] reasons = empty ? [] : [first, second];
            var multiple = new PdfSigningRefusedException(reasons);
            var blank = new PdfSigningRefusedException();
            var single = new PdfSigningRefusedException(first);
            var nested = new PdfSigningRefusedException(second, single);
            return multiple.Reasons.SequenceEqual(reasons) && blank.Reasons.Count == 0 && multiple.Message == (empty ? blank.Message : $"{first} {second}")
                && single.Message == first && single.Reasons.SequenceEqual([first]) && nested.Message == second && nested.Reasons.SequenceEqual([second])
                && ReferenceEquals(nested.InnerException, single);
        });
}
