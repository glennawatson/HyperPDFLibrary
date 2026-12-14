// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks tile validity against the position of the last visible byte.</summary>
public sealed class PdfTileTargetFuzzTests
{
    /// <summary>Visible bytes, not trailing row padding, determine whether the buffer fits.</summary>
    [Test]
    public void ValidityMatchesLastPixel() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (w, h, padding) =>
    {
        const int Channels = 4;
        var width = w + 1;
        var height = h + 1;
        var stride = (width * Channels) + padding;
        var pixels = new byte[((height - 1) * stride) + (width * Channels)];
        var tile = new PdfTileTarget(pixels, width, height, stride);
        tile.Pixels[^1] = padding;
        return tile.IsValid && pixels[^1] == padding && tile.Width == width && tile.Height == height && tile.Stride == stride
            && !new PdfTileTarget(pixels.AsSpan(1), width, height, stride).IsValid && !new PdfTileTarget(pixels, width, 0, stride).IsValid
            && !new PdfTileTarget(pixels, 0, height, stride).IsValid && !new PdfTileTarget(pixels, width, height, (width * Channels) - 1).IsValid
            && !new PdfTileTarget(pixels, int.MaxValue, height, int.MaxValue).IsValid;
    });
}
