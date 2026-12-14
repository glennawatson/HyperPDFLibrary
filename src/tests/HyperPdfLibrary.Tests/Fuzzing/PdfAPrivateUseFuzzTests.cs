// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks every edge of Unicode's three private use areas independently of PDF string encoding.</summary>
public sealed class PdfAPrivateUseFuzzTests
{
    /// <summary>The BMP and supplementary areas match Unicode's private-use general category. Noncharacters at the end of the supplementary planes do not.</summary>
    [Test]
    public void PrivateUseMatchesTheUnicodeCategory() =>
        Gen.Select(Gen.OneOf(0xDFFF, 0xE000, 0xF8FF, 0xF900, 0xEFFFF, 0xF0000, 0xFFFFD, 0xFFFFE, 0xFFFFF, 0x100000, 0x10FFFD, 0x10FFFE, 0x10FFFF), Gen.Bool)
            .Sample(static (code, missing) =>
            {
                var valid = Rune.TryCreate(code, out var rune);
                var expected = valid && Rune.GetUnicodeCategory(rune) == UnicodeCategory.PrivateUse;
                return PdfAPrivateUse.IsPrivateUse(code) == expected && PdfAPrivateUse.Contains(missing ? null : $"A{rune}Z") == (!missing && expected);
            });
}
