// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Export;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Writes pictures with opaque, clear and part-clear pixels as every file format.</summary>
public sealed class RasterAlphaFuzzTests
{
    /// <summary>The widest and tallest picture.</summary>
    private const int LongestSide = 6;

    /// <summary>The bytes of a pixel.</summary>
    private const int Channels = 4;

    /// <summary>The number of pictures.</summary>
    private const int Samples = 600;

    /// <summary>A picture of any transparency is written as a file in every format.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [Test]
    public void EveryFormatTakesTransparency(CancellationToken cancellationToken) =>
        Gen.Select(
            Gen.Int[1, LongestSide],
            Gen.Int[1, LongestSide],
            Gen.OneOf(Gen.Const(byte.MaxValue), Gen.Const(byte.MinValue), Gen.Byte).Array[LongestSide * LongestSide],
            Gen.Enum<PdfRasterFileFormat>())
            .Sample(
                (width, height, alpha, format) =>
                {
                    var pixels = new byte[width * height * Channels];
                    for (var i = 0; i < width * height; i++)
                    {
                        // Premultiplied colour is never above its alpha.
                        pixels.AsSpan(i * Channels, Channels).Fill(alpha[i]);
                    }

                    var straight = PdfRasterFiles.Encode(new(PdfRasterFormat.Bgra32, width, height, pixels), format, cancellationToken);
                    var premultiplied = PdfRasterFiles.EncodePremultipliedBgra(pixels, width, height, width * Channels, cancellationToken);
                    return straight.Length > 0 && premultiplied.Length > 0;
                },
                iter: Samples);
}
