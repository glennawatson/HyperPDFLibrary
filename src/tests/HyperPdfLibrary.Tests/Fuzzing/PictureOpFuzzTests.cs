// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed.Pictures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that adding optional recording fields does not alter the original step or discard earlier fields.</summary>
public sealed class PictureOpFuzzTests
{
    /// <summary>Cloning an operation keeps independent fill, tile, stroke and mask values.</summary>
    [Test]
    public void ExtrasAreIndependent() => Gen.Byte.Sample(static seed =>
    {
        var original = new PictureOp(PictureOpKind.Fill, Matrix3x2.Identity);
        var tile = new PdfRect(0, 0, seed, 1);
        var move = Matrix3x2.CreateTranslation(seed, 1);
        var tiled = original with { Tile = tile };
        var transformed = original with { ShaderMatrix = move };
        var mask = original with { Table = [seed] };
        var full = mask with { Tile = tile, ShaderMatrix = move, Stroke = new(seed, 0, 0, 1, default, 0) };
        return original.Tile == default && original.ShaderMatrix == default && original.Table is null && original.Stroke == default
            && tiled.Tile == tile && transformed.ShaderMatrix == move && full.Tile == tile && full.ShaderMatrix == move
            && ReferenceEquals(full.Table, mask.Table) && full.Table is [var level] && level == seed && FuzzInputs.Near(full.Stroke.Width, seed);
    });
}
