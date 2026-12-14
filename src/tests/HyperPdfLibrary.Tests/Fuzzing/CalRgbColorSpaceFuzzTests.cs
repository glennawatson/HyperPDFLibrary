// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks calibrated RGB matrix order, white points and individual gamma defaults.</summary>
public sealed class CalRgbColorSpaceFuzzTests
{
    /// <summary>Single-colour and row conversion agree with the explicit calibrated-to-XYZ transform.</summary>
    [Test]
    public void MatrixGammaAndWhitePoint() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (a, b, c) =>
    {
        var dictionary = new PdfDictionary(null);
        var rgb = new float[PdfColorSpace.RgbComponents];
        float[] input = [a / (float)byte.MaxValue, b / (float)byte.MaxValue, c / (float)byte.MaxValue];
        var expected = new float[rgb.Length];
        var white = WhitePointConverter.D65;
        var space = CalRgbColorSpace.Parse(null);
        CalRgbColorSpace.Parse(dictionary).ToRgb(input, expected);
        space.ToRgb(input, rgb);
        if (!rgb.SequenceEqual(expected))
        {
            return false;
        }

        white.ToRgb(input[0], input[1], input[^1], expected);
        if (space.Kind != PdfColorSpaceKind.CalRgb || space.Components != rgb.Length || !rgb.SequenceEqual(expected))
        {
            return false;
        }

        dictionary.Add(KnownName.Matrix, FixTestHelpers.Numbers(1));
        dictionary.Add(KnownName.Gamma, FixTestHelpers.Numbers(0, -1, 1));
        var invalid = CalRgbColorSpace.Parse(dictionary);
        invalid.ToRgb(input, rgb);
        if (!rgb.SequenceEqual(expected))
        {
            return false;
        }

        dictionary.Set(KnownName.Matrix, FixTestHelpers.Numbers(0, 1, 0, 0, 0, 1, 1, 0, 0));
        dictionary.Set(KnownName.Gamma, FixTestHelpers.Numbers(1, 1, sizeof(ushort)));
        dictionary.Set(KnownName.WhitePoint, FixTestHelpers.Numbers(1, 1, 1));
        var rotated = CalRgbColorSpace.Parse(dictionary);
        rotated.ToRgb(input, rgb);
        new WhitePointConverter(1, 1, 1).ToRgb(MathF.Pow(input[^1], sizeof(ushort)), input[0], input[1], expected);
        return rgb.SequenceEqual(expected) && PdfColorSpaceFuzzTests.RowMatches(rotated, [a, b, c, a, b, c, c, b, a, a, b, c]);
    });

    /// <summary>Only complete positive white points with unit Y replace D65.</summary>
    [Test]
    public void InvalidWhitePointsUseD65() => Gen.Byte.Sample(static seed =>
    {
        var dict = new PdfDictionary(null);
        foreach (var values in new float[][] { [seed], [0, 1, 1], [1, 1, 0], [1, -1, 1] })
        {
            dict.Set(KnownName.WhitePoint, FixTestHelpers.Numbers(values));
            if (!ReferenceEquals(WhitePointConverter.FromDictionary(dict), WhitePointConverter.D65))
            {
                return false;
            }
        }

        return true;
    });
}
