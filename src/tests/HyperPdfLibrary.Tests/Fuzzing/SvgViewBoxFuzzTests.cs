// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how the view box maps its origin and axes into a rectangular viewport.</summary>
public sealed class SvgViewBoxFuzzTests
{
    /// <summary>Meet and slice preserve proportions, while none maps the box edge to edge.</summary>
    [Test]
    public void AlignmentControlsTheMappedOrigin() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.OneOf(null, string.Empty, "short", "xMinYMax", "xMaxYMin slice", "xMidYMid meet", "none slice")).Sample(static (offset, wide, aspect) =>
        {
            const int LongSide = 4;
            const int Half = 2;
            var viewport = wide ? new Vector2(LongSide, Half) : new Vector2(Half, LongSide);
            var matrix = SvgViewBox.Fit(aspect, new(offset, offset, 1, 1), viewport, out var clip);
            var origin = Vector2.Transform(new(offset), matrix);
            var end = Vector2.Transform(new(offset + 1), matrix);
            if (aspect == "none slice")
            {
                return !clip && origin == Vector2.Zero && end == viewport;
            }

            var slice = aspect == "xMaxYMin slice";
            var extent = new Vector2(slice ? LongSide : Half);
            var spare = viewport - extent;
            var start = aspect switch
            {
                "xMinYMax" => new Vector2(0, spare.Y),
                "xMaxYMin slice" => new Vector2(spare.X, 0),
                _ => spare / Half,
            };
            return clip == slice && origin == start && end == start + extent;
        });
}
