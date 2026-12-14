// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Tests.Graphics;
using static HyperPdfLibrary.Tests.Graphics.IccTestProfileBuilder;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks ICC row conversion, source ranges, alternates and rendering-specific palettes.</summary>
public sealed class IccBasedColorSpaceFuzzTests
{
    /// <summary>Gray profiles and alternates resolve unit, narrower and wider decoded samples consistently.</summary>
    [Test]
    public void GrayProfilesAndAlternateRanges() => Gen.Byte.Sample(static sample =>
    {
        var data = Profile(Version2, "GRAY", "XYZ ", new Tag("kTRC", GammaCurve(1)));
        var transform = IccTransform.Create(data);
        if (transform is not { Components: 1 })
        {
            return false;
        }

        const float half = 0.5F;
        foreach (var range in new float[][] { [0, 1], [half, 1], [-1, 1], [0, 1 + 1] })
        {
            foreach (var conversion in new[] { null, transform })
            {
                var space = new IccBasedColorSpace(PdfColorSpace.DeviceGray, range, conversion);
                var initial = new float[space.Components];
                space.GetInitialColor(initial);
                if (space.Kind != PdfColorSpaceKind.IccBased || !ReferenceEquals(space.Alternate, PdfColorSpace.DeviceGray) || !FuzzInputs.Near(initial[0], Math.Max(range[0], 0))
                    || !PdfColorSpaceFuzzTests.RowMatches(space, [sample, sample, 0, byte.MaxValue]))
                {
                    return false;
                }
            }
        }

        var rgb = new float[PdfColorSpace.RgbComponents];
        transform.ToRgb([float.NaN], rgb);
        var black = rgb.ToArray();
        transform.ToRgb([0], rgb);
        return rgb.SequenceEqual(black) && transform.NormalizeRange([0, float.NaN]) is null && transform.NormalizeRange([0, 1 + 1]) is null;
    });

    /// <summary>Indexed spaces rebuild their lookup for an ICC rendering that changes the mapped base.</summary>
    [Test]
    public void RenderingMapsIndexedEntries() => Gen.Byte.Array[sizeof(uint)].Sample(static inks =>
    {
        var space = BlackPointCompensationTests.IccSpace(BlackPointCompensationTests.CmykProfile(), inks.Length);
        var indexed = new IndexedColorSpace(space, 1, [.. inks, .. inks]);
        var intent = new IccRendering(IccIntent.Perceptual, false);
        var variant = indexed.ForRendering(intent);
        var output = new byte[sizeof(uint)];
        var expected = new byte[sizeof(uint)];
        variant.ConvertRow([1], output, 1);
        space.ForRendering(intent).ConvertRow(inks, expected, 1);
        return !ReferenceEquals(variant, indexed) && ReferenceEquals(variant, indexed.ForRendering(intent)) && output.SequenceEqual(expected);
    });
}
