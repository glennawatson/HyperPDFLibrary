// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Images;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the reduction of uniform stencil, grayscale and premultiplied colour images.</summary>
public sealed class ImageBoxReductionFuzzTests
{
    /// <summary>Reducing a uniform rectangle keeps its value and rounds its dimensions up at every edge.</summary>
    /// <param name="cancellationToken">Cancels pixel reduction.</param>
    [Test]
    public void UniformPixelsSurvivePartialBlocks(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.Bool).Sample((seed, interpolate) =>
    {
        var width = 1 + (seed % 0x10);
        const int height = 3;
        foreach (var mode in new[] { 0, 1, sizeof(ushort) })
        {
            var bytes = Enumerable.Repeat(seed, width * height * (mode == 0 ? sizeof(uint) : 1)).ToArray();
            var image = new PdfImageData(width, height, bytes, mode == 1, interpolate, PdfImageCodec.None) { IsGray = mode == sizeof(ushort) };
            var result = ImageBoxReduction.Reduce(image, 1, cancellationToken);
            if (result.Width != (width + 1) / sizeof(ushort) || result.Height != sizeof(ushort) || result.IsStencilMask != image.IsStencilMask || result.IsGray != image.IsGray
                || result.Interpolate != interpolate || result.Pixels.AsSpan().ContainsAnyExcept(seed))
            {
                return false;
            }
        }

        return true;
    });
}
