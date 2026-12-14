// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the two supported vowel decompositions and neighbouring Thai and Lao characters.</summary>
public sealed class SaraAmFuzzTests
{
    /// <summary>Each sign splits into the nasal mark and long vowel of the same script.</summary>
    [Test]
    public void OnlyAmSplits() => Gen.Byte.Sample(static seed =>
    {
        for (var i = 0; i <= byte.MaxValue; i++)
        {
            var code = 0x0E00 | ((i + seed) & byte.MaxValue);
            var split = SaraAm.TrySplit(code, out var mark, out var vowel);
            if (split != (code is 0x0E33 or 0x0EB3) || mark != (split ? code + 0x1A : 0) || vowel != (split ? code - 1 : 0))
            {
                return false;
            }
        }

        return true;
    });
}
