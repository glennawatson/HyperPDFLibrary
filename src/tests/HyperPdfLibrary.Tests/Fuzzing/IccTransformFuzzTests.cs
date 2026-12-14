// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperCodecs.Images.Icc;
using HyperPdfLibrary.Graphics.Colors;
using static HyperPdfLibrary.Tests.Graphics.IccTestProfileBuilder;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks ICC rendering variants and scalar, packed and decoded component ranges.</summary>
public sealed class IccTransformFuzzTests
{
    /// <summary>An unsupported profile has no black point, and unrelated errors are never treated as colour conversion failures.</summary>
    /// <param name="cancellationToken">Cancels reading the profile header.</param>
    [Test]
    public void CompensationNeedsReadableTables(CancellationToken cancellationToken) => Gen.Byte.Sample(seed =>
    {
        var data = Profile(Version2, "RGB ", "XYZ ", new Tag("cprt", [.. "text"u8, 0, 0, 0, 0, seed, 0]));
        var profile = IccProfile.Read(data, cancellationToken);
        return IccTransform.Compensation(profile, false, IccLookupIntent.RelativeColorimetric) is null && IccTransform.Create(data) is null
            && IccTransform.IsProfileError(new ArgumentException()) && !IccTransform.IsTableError(new ArgumentException())
            && IccTransform.IsTableError(new InvalidDataException()) && IccTransform.IsTableError(new NotSupportedException())
            && !IccTransform.IsProfileError(new OperationCanceledException(cancellationToken));
    });

    /// <summary>Lab uses a lightness scale and signed chroma; matrix and lookup profiles cache independent rendering choices.</summary>
    [Test]
    public void ProfileRangesAndVariants() => Gen.Byte.Sample(
        static seed =>
    {
        const int rgbChannels = 3;
        const string lab = "Lab ";
        var lut = Lut8(rgbChannels, sizeof(short), static channels => channels);
        byte[][] profiles =
        [
            Profile(Version4, lab, lab, new Tag("A2B0", lut), new Tag("A2B1", lut), new Tag("A2B2", lut)),
            Profile(Version2, "GRAY", "XYZ ", new Tag("kTRC", GammaCurve(1))),
            Profile(Version2, "GRAY", "XYZ ", new Tag("kTRC", TableCurve(1D / sizeof(uint), 1))),
        ];
        foreach (var profile in profiles)
        {
            var root = IccTransform.Create(profile)!;
            var channels = root.Components;
            var labInput = channels == rgbChannels;
            var range = root.DefaultRange ?? [0, 1];
            var decode = root.NormalizeRange(range);
            if (decode is null || !decode.SequenceEqual(Enumerable.Range(0, channels * sizeof(short)).Select(static index => (float)(index & 1)))
                || root.NormalizeRange([float.NaN]) is not null || root.NormalizeRange([float.PositiveInfinity]) is not null || root.NormalizeRange([-1]) is not null)
            {
                return false;
            }

            foreach (var intent in Enum.GetValues<IccIntent>())
            {
                foreach (var compensate in new[] { false, true })
                {
                    var choice = new IccRendering(intent, compensate);
                    var variant = root.ForRendering(choice);
                    var input = labInput ? new float[] { seed % 0x64, 0, 0 } : [seed / (float)byte.MaxValue];
                    var first = new float[rgbChannels];
                    var again = new float[rgbChannels];
                    variant.ToRgb(input, first);
                    variant.ToRgb(input, again);
                    if (!first.SequenceEqual(again) || !Array.TrueForAll(first, float.IsFinite) || !SharesPreparedRendering(root, choice, variant))
                    {
                        return false;
                    }

                    var samples = Enumerable.Repeat(seed, channels).ToArray();
                    var pixel = new byte[sizeof(uint)];
                    variant.ConvertRow(samples, pixel, 1);
                    if (pixel[^1] != byte.MaxValue)
                    {
                        return false;
                    }

                    pixel[^1] = 0;
                    variant.ConvertRow(samples, pixel, 1, decode);
                    if (pixel[^1] != byte.MaxValue)
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    },
        iter: sizeof(uint));

    /// <summary>Checks the cache with and without a prior fast-path read.</summary>
    /// <param name="root">The original profile.</param>
    /// <param name="choice">The requested rendering.</param>
    /// <param name="variant">The already selected rendering.</param>
    /// <returns>Whether all readers see the same rendering and row lookup.</returns>
    private static bool SharesPreparedRendering(IccTransform root, IccRendering choice, IccTransform variant)
    {
        var prepared = variant.GetOrPrepareLookup();
        return ReferenceEquals(variant.GetOrPrepareLookup(), prepared) && ReferenceEquals(root.GetOrCreateRendering(choice), variant) && ReferenceEquals(variant, root.ForRendering(choice));
    }
}
