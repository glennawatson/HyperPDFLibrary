// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks conservative raster bounds for fractional, non-finite and very large coordinates.</summary>
public sealed class PixelRectFuzzTests
{
    /// <summary>Finite rectangles retain their visible intersection even if adding their edges would overflow a float.</summary>
    [Test]
    public void FiniteBoundsAreConservative() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (x, y) =>
    {
        const float fraction = 0.25F;
        var visible = new PixelRect(0, 0, x + 1, y + 1);
        var huge = PixelRect.Around(-x, -y, float.MaxValue, float.MaxValue);
        var small = PixelRect.Around(x + fraction, y + fraction, x + 1 + fraction, y + 1 + fraction);
        return !visible.IsEmpty && visible.Width == x + 1 && visible.Height == y + 1 && huge.Intersect(visible) == visible
            && small.Intersect(visible) == new PixelRect(x, y, x + 1, y + 1) && small.Width == sizeof(ushort) && small.Height == sizeof(ushort)
            && new PixelRect(x, y, x, y + 1).IsEmpty && new PixelRect(x, y, x + 1, y).IsEmpty
            && PixelRect.Around(float.NaN, y, x, y).IsEmpty && PixelRect.Around(x, float.PositiveInfinity, x, y).IsEmpty;
    });
}
