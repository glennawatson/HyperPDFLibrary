// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the Lab decode ranges, neutral point and white point conversion.</summary>
public sealed class LabColorSpaceFuzzTests
{
    /// <summary>The maximum lightness and default chroma magnitude.</summary>
    private const int White = 100;

    /// <summary>Both chroma ranges must be ordered; otherwise both default to the full range.</summary>
    [Test]
    public void RangesAndRowDecoding() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (l, a, b) =>
    {
        float[] defaults = [0, White, -White, White, -White, White];
        var dictionary = new PdfDictionary(null);
        var space = LabColorSpace.Parse(null);
        if (space.Kind != PdfColorSpaceKind.Lab || space.Components != PdfColorSpace.RgbComponents
            || !space.GetDefaultDecode(1).SequenceEqual(defaults) || !LabColorSpace.Parse(dictionary).ByteDecode.SequenceEqual(defaults))
        {
            return false;
        }

        foreach (var range in new float[][] { [a], [a + 1, a, b, b + 1], [a, a + 1, b + 1, b], [a, a + 1, b, b + 1] })
        {
            dictionary.Set(KnownName.Range, FixTestHelpers.Numbers(range));
            var parsed = LabColorSpace.Parse(dictionary);
            var ordered = range.Length == sizeof(uint) && range[0] <= range[1] && range[0x02] <= range[^1];
            var expected = ordered ? [0, White, .. range] : defaults;
            var zero = new float[PdfColorSpace.RgbComponents];
            parsed.GetInitialColor(zero);
            if (!parsed.ByteDecode.SequenceEqual(expected) || zero[0] is not 0 || !FuzzInputs.Near(zero[1], ordered ? a : 0) || !FuzzInputs.Near(zero[^1], ordered ? b : 0)
                || !PdfColorSpaceFuzzTests.RowMatches(parsed, [l, a, b, l, a, b, 0, 0, 0, l, a, b]))
            {
                return false;
            }
        }

        return true;
    });
}
