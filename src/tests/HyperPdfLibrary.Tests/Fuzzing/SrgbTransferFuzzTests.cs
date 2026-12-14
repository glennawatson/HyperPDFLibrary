// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the clamped and signed forms of the sRGB optoelectronic transfer function.</summary>
public sealed class SrgbTransferFuzzTests
{
    /// <summary>The signed function is odd, agrees with the clamped function from zero to one and follows the linear toe.</summary>
    [Test]
    public void EncodingAcrossBreakpoints() => Gen.Byte.Sample(static seed =>
    {
        const float slope = 12.92F;
        const float limit = 0.0031308F;
        var fraction = seed / (float)byte.MaxValue;
        foreach (var x in new[] { 0, fraction * limit, limit, float.BitIncrement(limit), fraction, 1, 1 + fraction })
        {
            var encoded = SrgbTransfer.EncodeExtended(x);
            if (!FuzzInputs.Near(-encoded, SrgbTransfer.EncodeExtended(-x)) || !FuzzInputs.Near(Math.Clamp(encoded, 0, 1), SrgbTransfer.Encode(x))
                || !FuzzInputs.Near(SrgbTransfer.Encode(-x), 0) || (x <= limit && !FuzzInputs.Near(encoded, x * slope)))
            {
                return false;
            }
        }

        return SrgbTransfer.Encode(float.NaN) is 0;
    });
}
