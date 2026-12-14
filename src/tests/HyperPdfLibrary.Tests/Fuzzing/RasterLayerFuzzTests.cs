// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks owned layers resize, row copies and uniform fills.</summary>
public sealed class RasterLayerFuzzTests
{
    /// <summary>Copying a resized layer preserves each visible row and does not share its storage.</summary>
    [Test]
    public void ResizedLayersOwnTheirPixels() => Gen.Select(Gen.Byte, Gen.Byte, Gen.UInt).Sample(static (x, y, pixel) =>
    {
        const int limit = 16;
        var w = (x % limit) + 1;
        var h = (y % limit) + 1;
        using var source = new RasterLayer();
        using var destination = new RasterLayer();
        source.Resize(w, h);
        destination.Resize(w + 1, h + 1);
        destination.Resize(w, h);
        source.Fill(pixel);
        source.Row(h - 1)[w - 1] = ~pixel;
        destination.CopyFrom(source);
        if (!source.OwnedPixels.SequenceEqual(destination.OwnedPixels) || destination.Row(h - 1)[w - 1] != ~pixel)
        {
            return false;
        }

        destination.Fill(~pixel);
        return !destination.OwnedPixels.ContainsAnyExcept(~pixel) && !source.OwnedPixels[..^1].ContainsAnyExcept(pixel);
    });
}
