// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Content;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the scale and oversampling buckets used to cache tiling pattern cells.</summary>
public sealed class ContentColorsFuzzTests
{
    /// <summary>A power far outside the small cache range but representable by a finite float.</summary>
    private const int Exponent = 120;

    /// <summary>The largest low-zoom scale and the middle oversampling factor.</summary>
    private const int MidFactor = 2;

    /// <summary>Extreme finite scales saturate rather than reverting to the unit-scale bucket.</summary>
    [Test]
    public void FinitePatternScaleClampsAtBothEnds() =>
        Gen.Select(Gen.Int[-Exponent, Exponent], Gen.Bool, Gen.Bool).Sample(static (power, rotate, between) =>
        {
            var scale = MathF.ScaleB(1, power);
            scale = between ? float.BitIncrement(scale) : scale;
            var matrix = rotate ? new Matrix3x2(0, -scale, scale, 0, 1, 1) : Matrix3x2.CreateScale(scale);
            var expected = Math.Clamp(power + (between ? 1 : 0), ContentColors.MinPatternExponent, ContentColors.MaxPatternExponent);
            return ContentColors.PatternScaleBucket(matrix) == expected && ContentColors.PatternScaleBucket(default) == 0
                && ContentColors.PatternScaleBucket(Matrix3x2.CreateScale(float.PositiveInfinity)) == 0;
        });

    /// <summary>Low zoom never requests more samples than a higher zoom.</summary>
    [Test]
    public void OversamplingUsesZoomBandLimits() =>
        FuzzShapes.Cycle(static shape => Gen.Const(shape.Pick(0F, 1F / MidFactor, float.BitIncrement(1F / MidFactor), 1F, float.BitIncrement(1F), float.PositiveInfinity))).Sample(static scale =>
            ContentColors.PatternOversample(scale) == (scale <= 1F / MidFactor ? 1 : AboveLowZoom(scale)));

    /// <summary>Gets the requested density above the low-zoom band.</summary>
    /// <param name="scale">The zoom scale.</param>
    /// <returns>The middle or upper density.</returns>
    private static int AboveLowZoom(float scale) => scale <= 1 ? MidFactor : ContentColors.MaxPatternOversample;
}
