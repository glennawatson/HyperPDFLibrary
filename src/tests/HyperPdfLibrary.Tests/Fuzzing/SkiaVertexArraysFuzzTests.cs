// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Rendering;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the native arrays a drawing session reuses before constructing mesh resources.</summary>
public sealed class SkiaVertexArraysFuzzTests
{
    /// <summary>Same-length conversions overwrite only their own array, without swapping position and texture channels.</summary>
    [Test]
    public void ArraysAreExactLengthAndIndependent() => Gen.Byte.Sample(static channel =>
    {
        var arrays = new SkiaVertexArrays();
        var point = new PdfPoint(channel, -channel);
        var uv = new PdfPoint(-channel, channel);
        var color = new PdfColor(channel, 1, 0, byte.MaxValue);
        var positions = arrays.Positions([point]);
        var texture = arrays.Texture([uv]);
        var colors = arrays.Colors([color]);
        return positions is [{ } p] && p == new SKPoint(channel, -channel) && texture is [{ } t] && t == new SKPoint(-channel, channel)
            && colors is [{ } c] && c == new SKColor(channel, 1, 0) && !ReferenceEquals(texture, positions)
            && ReferenceEquals(positions, arrays.Positions([uv])) && positions[0] == t
            && ReferenceEquals(colors, arrays.Colors([PdfColor.Black])) && colors[0] == SKColors.Black
            && arrays.Texture([]).Length == 0 && arrays.Colors([]).Length == 0;
    });
}
