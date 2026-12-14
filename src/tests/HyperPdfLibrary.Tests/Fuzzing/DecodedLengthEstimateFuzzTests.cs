// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the reservation size for known image sample layouts, without allocating pixel data.</summary>
public sealed class DecodedLengthEstimateFuzzTests
{
    /// <summary>Number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The deepest supported sample.</summary>
    private const int MaximumBits = 16;

    /// <summary>The largest ratio of decoded length to encoded length.</summary>
    private const int Expansion = 1032;

    /// <summary>RGB and Lab components.</summary>
    private const int Rgb = 3;

    /// <summary>CMYK components.</summary>
    private const int Cmyk = 4;

    /// <summary>Device, array, mask and profile layouts predict row padding and the row's predictor byte.</summary>
    [Test]
    public void RowsMatchSampleLayout() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (width, height, depth, encoded) =>
        {
            var profile = new PdfDictionary(null);
            profile.Set(KnownName.N, PdfValue.FromInteger(Rgb));
            var icc = PdfValue.FromStream(new(profile, []));
            return Check(PdfValue.FromName(KnownName.DeviceRGB), Rgb) && Check(PdfValue.FromName(KnownName.DeviceCMYK), Cmyk) && Check(PdfValue.FromName(KnownName.DeviceGray), 1)
                && Check(default, 0) && Check(default, 1, true)
                && Check(ArraySpace(KnownName.ICCBased, icc), Rgb) && Check(ArraySpace(KnownName.ICCBased, default), 0)
                && Check(ArraySpace(KnownName.Indexed, default), 1) && Check(ArraySpace(KnownName.CalGray, default), 1)
                && Check(ArraySpace(KnownName.CalRGB, default), Rgb) && Check(ArraySpace(KnownName.Lab, default), Rgb)
                && Check(ArraySpace(KnownName.None, default), 0) && Check(PdfValue.FromArray(new(null)), 0);

            bool Check(PdfValue space, int components, bool mask = false)
            {
                var dictionary = new PdfDictionary(null);
                dictionary.Set(KnownName.Width, PdfValue.FromInteger(width));
                dictionary.Set(KnownName.Height, PdfValue.FromInteger(height));
                dictionary.Set(KnownName.ColorSpace, space);
                dictionary.Set(KnownName.BitsPerComponent, PdfValue.FromInteger(depth));
                dictionary.Set(KnownName.ImageMask, PdfValue.FromBoolean(mask));
                var bits = mask ? 1 : Math.Clamp((int)depth, 1, MaximumBits);
                var row = ((width * components * bits) + ByteBits - 1) / ByteBits;
                var expected = width == 0 || components == 0 ? 0 : Math.Min((row + 1) * height, Expansion * encoded);
                return DecodedLengthEstimate.ForImage(dictionary, encoded) == expected;
            }
        });

    /// <summary>A declared row that cannot fit in the decoder is capped by the encoded length.</summary>
    [Test]
    public void LargeDimensionsAreOnlyAHint() =>
        Gen.Byte.Sample(static encoded =>
        {
            var dictionary = new PdfDictionary(null);
            dictionary.Set(KnownName.Width, PdfValue.FromInteger(int.MaxValue));
            dictionary.Set(KnownName.Height, PdfValue.FromInteger(int.MaxValue));
            dictionary.Set(KnownName.ColorSpace, PdfValue.FromName(KnownName.DeviceCMYK));
            return DecodedLengthEstimate.ForImage(dictionary, encoded) == Expansion * encoded;
        });

    /// <summary>Builds a two-element array colour space.</summary>
    /// <param name="family">The family name.</param>
    /// <param name="parameter">Its parameter.</param>
    /// <returns>The colour space value.</returns>
    private static PdfValue ArraySpace(KnownName family, PdfValue parameter) => PdfValue.FromArray(new(null, [PdfValue.FromName(family), parameter]));
}
