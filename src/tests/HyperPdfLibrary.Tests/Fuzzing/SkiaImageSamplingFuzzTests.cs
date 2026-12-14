// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Render.Skia.Images;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks sampling against the transformed width, including a quarter-turn rotation.</summary>
public sealed class SkiaImageSamplingFuzzTests
{
    /// <summary>Reduction and requested interpolation use mipmaps only when smoothing is enabled.</summary>
    [Test]
    public void SamplingFollowsPhysicalWidth() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (pixels, width, interpolate, smooth) =>
    {
        var sampling = SkiaImageSampling.Choose(pixels, new(0, width, -width, 0, 1, 1), interpolate, smooth);
        var linear = smooth && (interpolate || pixels >= width);
        return sampling.Filter == (linear ? SKFilterMode.Linear : SKFilterMode.Nearest)
            && sampling.Mipmap == (linear ? SKMipmapMode.Linear : SKMipmapMode.None);
    });
}
