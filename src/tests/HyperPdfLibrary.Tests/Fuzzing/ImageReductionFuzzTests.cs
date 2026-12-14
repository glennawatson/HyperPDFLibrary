// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the largest safe display reduction for an image and its masks.</summary>
public sealed class ImageReductionFuzzTests
{
    /// <summary>Each size constraint and mask must allow the same reduction. Box averaging can reduce an image without native codec support.</summary>
    [Test]
    public void CodecAndMaskEligibility() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (level, array) =>
    {
        var halvings = 1 + (level % sizeof(uint));
        var side = 1 << halvings;
        var dict = new PdfDictionary(null);
        dict.Set(KnownName.Width, PdfValue.FromInteger(side));
        dict.Set(KnownName.Height, PdfValue.FromInteger(side));
        var mask = new PdfDictionary(null);
        var stream = PdfValue.FromStream(new(mask, []));
        foreach (var format in new[] { KnownName.JBIG2Decode, KnownName.JPXDecode, KnownName.FlateDecode })
        {
            var filter = PdfValue.FromName(format);
            dict.Set(KnownName.Filter, array ? FixTestHelpers.Array(filter) : filter);
            foreach (var entry in new[] { KnownName.Mask, KnownName.SMask })
            {
                foreach (var supported in new[] { false, true })
                {
                    dict.Set(entry, stream);
                    mask.Set(KnownName.Filter, PdfValue.FromName(supported ? KnownName.JPXDecode : KnownName.FlateDecode));
                    var expected = supported && format != KnownName.FlateDecode ? halvings : 0;
                    if (ImageReduction.Select(dict, Matrix3x2.Identity, 1) != expected || ImageReduction.Select(dict, 1, 1) != expected
                        || ImageReduction.NativeLevels(dict, halvings) != expected || ImageReduction.NativeLevels(dict, 0) != 0
                        || ImageReduction.Select(dict, Matrix3x2.Identity, 1, true) != halvings)
                    {
                        return false;
                    }
                }

                dict.Set(entry, default);
            }
        }

        dict.Set(KnownName.Filter, FixTestHelpers.Array(PdfValue.FromName(KnownName.JPXDecode)));
        dict.Set(KnownName.Mask, FixTestHelpers.Numbers(level));
        if (ImageReduction.NativeLevels(dict, 1) != 0)
        {
            return false;
        }

        dict.Set(KnownName.Mask, default);
        return ImageReduction.Select(dict, 0, 1) == 0 && ImageReduction.Select(dict, 1, 0) == 0
            && ImageReduction.Select(dict, Matrix3x2.Identity, float.NaN) == 0 && ImageReduction.Select(dict, Matrix3x2.Identity, -1) == 0
            && ImageReduction.Select(dict, Matrix3x2.Identity, (float)side) == 0;
    });

    /// <summary>Invalid axes cannot be reduced and sizing at the signed integer boundary still rounds upward.</summary>
    [Test]
    public void TransformsAndRoundedDimensions() => Gen.Byte.Sample(static seed =>
    {
        var levels = 1 + (seed % sizeof(uint));
        var step = 1 << levels;
        var width = int.MaxValue - seed;
        var reduced = (int)(((long)width + step - 1) / step);
        var side = step * (seed + 1);
        foreach (var invalid in new[] { 0, float.PositiveInfinity, float.NaN })
        {
            if (ImageReduction.Select(side, side, Matrix3x2.CreateScale(invalid, 1), 1) != 0 || ImageReduction.Select(side, side, Matrix3x2.CreateScale(1, invalid), 1) != 0)
            {
                return false;
            }
        }

        return ImageReduction.Select(side, side, Matrix3x2.CreateScale(seed + 1), 1) == levels && ImageBoxReduction.ReducedSize(width, levels) == reduced
            && ImageReduction.RemainingLevels(width, reduced, levels + 1) == 1 && ImageReduction.RemainingLevels(width, 0, levels) == 0
            && ImageReduction.Select(0, side, Matrix3x2.Identity, 1) == 0 && ImageReduction.Select(side, 0, Matrix3x2.Identity, 1) == 0
            && ImageReduction.Select(side, side, Matrix3x2.Identity, float.PositiveInfinity) == 0 && ImageReduction.Select(side, side, Matrix3x2.Identity, 0) == 0;
    });
}
