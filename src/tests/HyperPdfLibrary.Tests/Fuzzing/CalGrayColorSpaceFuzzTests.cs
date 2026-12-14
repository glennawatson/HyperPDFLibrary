// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks calibrated gray with missing, valid and invalid gamma values.</summary>
public sealed class CalGrayColorSpaceFuzzTests
{
    /// <summary>Scalar and row conversions agree on luminance, including when gamma defaults to one.</summary>
    [Test]
    public void GammaControlsLuminance() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (sample, gamma) =>
    {
        var gray = sample / (float)byte.MaxValue;
        var options = new PdfDictionary(null);
        var inherited = CalGrayColorSpace.Parse(null);
        foreach (var exponent in new[] { (float)gamma, 0, -1, float.NaN, float.PositiveInfinity })
        {
            var space = new CalGrayColorSpace(exponent);
            var expected = SrgbTransfer.Encode(MathF.Pow(gray, float.IsFinite(exponent) && exponent > 0 ? exponent : 1));
            if (!Matches(space, gray, sample, expected))
            {
                return false;
            }
        }

        var defaultValue = SrgbTransfer.Encode(gray);
        if (!Matches(inherited, gray, sample, defaultValue) || !Matches(CalGrayColorSpace.Parse(options), gray, sample, defaultValue))
        {
            return false;
        }

        options.Add(KnownName.Gamma, PdfValue.FromInteger(gamma));
        return Matches(CalGrayColorSpace.Parse(options), gray, sample, SrgbTransfer.Encode(MathF.Pow(gray, Math.Max((int)gamma, 1))));
    });

    /// <summary>Checks the neutral float channels and the rounded opaque BGRA pixel.</summary>
    /// <param name="space">The colour space.</param>
    /// <param name="gray">The normalized channel.</param>
    /// <param name="sample">Its byte representation.</param>
    /// <param name="expected">The encoded channel.</param>
    /// <returns>Whether all channels agree.</returns>
    private static bool Matches(CalGrayColorSpace space, float gray, byte sample, float expected)
    {
        Span<float> channels = stackalloc float[PdfColorSpace.RgbComponents];
        Span<byte> row = stackalloc byte[sizeof(uint)];
        space.ToRgb([gray], channels);
        space.ConvertRow([sample], row, 1);
        var level = (byte)MathF.Round(expected * byte.MaxValue);
        return space.Components == 1 && space.Kind == PdfColorSpaceKind.CalGray && !channels.ContainsAnyExcept(expected)
            && !row[..^1].ContainsAnyExcept(level) && row[^1] == byte.MaxValue;
    }
}
