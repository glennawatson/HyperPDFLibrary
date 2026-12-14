// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks alpha plane selection, matte removal and resizing when mask and image dimensions differ.</summary>
public sealed class ImageMasksFuzzTests
{
    /// <summary>Two narrow images on opposite axes must not be enlarged to a combined surface beyond the decoded byte limit.</summary>
    [Test]
    public void CombinedImageCannotExceedPixelBudget() => Gen.Byte.Sample(static alpha =>
    {
        const int side = 0x4000;
        var colors = new byte[side * sizeof(uint)];
        colors.AsSpan().Fill(byte.MaxValue);
        var coverage = new byte[side];
        coverage.AsSpan().Fill(alpha);
        var image = new PdfImageData(side, 1, colors, false, false, PdfImageCodec.None);
        var mask = new PdfImageData(1, side, coverage, true, false, PdfImageCodec.None);
        var pools = new ScratchPools();
        try
        {
            var result = ImageMasks.Apply(image, mask, null, pools);
            return ReferenceEquals(result, image) && result.Pixels.AsSpan().IndexOfAnyExcept(alpha) < 0;
        }
        finally
        {
            pools.Close();
        }
    });

    /// <summary>All three mask layouts preserve coverage. Unblending a flat backdrop from itself leaves the backdrop colour.</summary>
    [Test]
    public void MaskLayoutsAgree() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (color, opacity, matte) =>
    {
        var pools = new ScratchPools();
        try
        {
            foreach (var format in new[] { 0, 1, sizeof(ushort) })
            {
                foreach (var width in new[] { 1, sizeof(ushort) })
                {
                    var alpha = format == 0 ? FixTestHelpers.Bgra(0, opacity, 0) : new byte[] { opacity };
                    var mask = new PdfImageData(width, 1, [.. alpha, .. alpha], format == 1, false, PdfImageCodec.None) { IsGray = format == sizeof(ushort) };
                    var pixel = FixTestHelpers.Bgra(color, 1, 0);
                    var image = new PdfImageData(1, 1, pixel, false, true, PdfImageCodec.None);
                    var output = ImageMasks.Apply(image, mask, matte ? new(color, 1, 0) : null, pools);
                    if (ReferenceEquals(image, output) != (width == 1) || output.Width != width || output.Height != 1 || !output.Interpolate)
                    {
                        return false;
                    }

                    for (var i = 0; i < width; i++)
                    {
                        var at = i * sizeof(uint);
                        if (output.Pixels[at] != 0 || output.Pixels[at + 1] != (int)Math.Round(opacity / (double)byte.MaxValue)
                            || output.Pixels[at + sizeof(ushort)] != (int)Math.Round(color * opacity / (double)byte.MaxValue) || output.Pixels[at + 0x03] != opacity)
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }
        finally
        {
            pools.Close();
        }
    });

    /// <summary>The matte needs exactly the numeric components of an unindexed colour space.</summary>
    [Test]
    public void MatteRequiresMatchingColourSpace() => Gen.Byte.Sample(static green =>
    {
        var dictionary = new PdfDictionary(null);
        var rgb = PdfColorSpace.DeviceRgb;
        if (ImageMasks.ReadMatte(dictionary, rgb) is not null)
        {
            return false;
        }

        dictionary.Set(KnownName.Matte, FixTestHelpers.Numbers(1, green / (float)byte.MaxValue, 0));
        var color = ImageMasks.ReadMatte(dictionary, rgb);
        if (color != new MatteColor(byte.MaxValue, green, 0) || ImageMasks.ReadMatte(dictionary, null) is not null
            || ImageMasks.ReadMatte(dictionary, PdfColorSpace.DeviceGray) is not null || ImageMasks.ReadMatte(dictionary, new IndexedColorSpace(rgb, 0, [1, 0, 0])) is not null)
        {
            return false;
        }

        dictionary.Set(KnownName.Matte, FixTestHelpers.Array(PdfValue.FromBoolean(false), PdfValue.FromInteger(1), PdfValue.FromInteger(0)));
        return ImageMasks.ReadMatte(dictionary, rgb) is null;
    });
}
