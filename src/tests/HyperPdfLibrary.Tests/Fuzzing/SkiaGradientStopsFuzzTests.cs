// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks conversion and reuse of the arrays copied by native gradient shaders.</summary>
public sealed class SkiaGradientStopsFuzzTests
{
    /// <summary>Matching lengths reuse the slot. A colliding length replaces, rather than resizes, an active array.</summary>
    [Test]
    public void StopPositionsAndColoursStayPaired() => Gen.Byte.Sample(static channel =>
    {
        const int collidingLength = 5;
        var cache = new SkiaGradientStops();
        var color = new PdfColor(1, 0, channel, channel);
        var colors = cache.Colors([color]);
        var positions = cache.Positions([channel]);
        return colors is [{ } c] && c == new SKColor(1, 0, channel, channel) && positions is [{ } p] && FuzzInputs.Near(p, channel)
            && ReferenceEquals(colors, cache.Colors([PdfColor.Black])) && colors[0] == SKColors.Black
            && ReferenceEquals(positions, cache.Positions([1])) && FuzzInputs.Near(positions[0], 1)
            && cache.Colors(new PdfColor[collidingLength]).Length == collidingLength && cache.Positions(new float[collidingLength]).Length == collidingLength
            && cache.Colors([]).Length == 0 && cache.Positions([]).Length == 0;
    });
}
