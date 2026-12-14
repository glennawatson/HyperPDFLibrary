// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed.Pictures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks repeated cell pixels, cache reuse, period scaling and the transparent gap outside a cell.</summary>
public sealed class TileShaderFuzzTests
{
    /// <summary>Repeating a flat cell gives the same colour before and after filtering, translation and alpha changes.</summary>
    [Test]
    public void SolidCellRepeatsAcrossTheDevice() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (blue, alpha) =>
    {
        using var picture = new ManagedPicture([new(PictureOpKind.Paint, Matrix3x2.Identity) { Color = 0xFF000000U | blue }], default);
        using var shader = new TileShader();
        var row = new uint[sizeof(ulong)];
        const float fraction = 1.5F;
        foreach (var scale in new[] { Vector2.One, new(fraction, 1), new(1, fraction), new(sizeof(ushort), 1), new(1, sizeof(ushort)) })
        {
            var matrix = Matrix3x2.CreateScale(scale);
            foreach (var opacity in new[] { byte.MaxValue, alpha })
            {
                if (!shader.Set(picture, new(1, 1, 0, 0), matrix, opacity))
                {
                    return false;
                }

                shader.Shade(-blue, alpha, row);
                var expected = ((uint)opacity << 0x18) | (uint)(((blue * opacity) + (byte.MaxValue / sizeof(ushort))) / byte.MaxValue);
                if (row.AsSpan().IndexOfAnyExcept(expected) >= 0)
                {
                    return false;
                }
            }
        }

        return TileShader.PixelsOf(float.MaxValue) == 0x800 && TileShader.PixelsOf(float.PositiveInfinity) == 0x800 && TileShader.PixelsOf(0) == 1;
    });

    /// <summary>Large periods preserve a small cell at full resolution. Singular transforms and empty or nonfinite periods cannot paint.</summary>
    [Test]
    public void LargePeriodsKeepTheUnpaintedGap() => Gen.Byte.Sample(static blue =>
    {
        const int side = 0x1000;
        var pixel = 0xFF000000U | blue;
        using var cell = new ManagedPicture([new(PictureOpKind.Paint, Matrix3x2.Identity) { Color = pixel }], default);
        var tile = new PdfRect(0, 0, side, side);
        using var period = TilePeriod.Compose(cell, new(0, 0, 1, 1), tile);
        using var shader = new TileShader();
        var identity = Matrix3x2.Identity;
        if (shader.Set(cell, new(0, 0, 0, 1), identity, 1) || shader.Set(cell, new(0, 0, 1, 0), identity, 1) || shader.Set(cell, tile, default, 1)
            || shader.Set(cell, new(0, 0, float.NaN, 1), identity, 1) || shader.Set(cell, tile, Matrix3x2.CreateTranslation(float.NaN, 0), 1)
            || !shader.Set(period, tile, identity, byte.MaxValue))
        {
            return false;
        }

        Span<uint> samples = stackalloc uint[sizeof(ushort)];
        shader.Shade(side, 0, samples);
        if (samples[0] != pixel || samples[1] != 0)
        {
            return false;
        }

        shader.Shade(0, side - 1, samples);
        return samples[0] == 0 && samples[1] == 0;
    });
}
