// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks glyph mask quantization and the finite coordinate limits.</summary>
public sealed class GlyphMaskPlacementFuzzTests
{
    /// <summary>Integer translations preserve the subpixel key and shift only the draw origin.</summary>
    [Test]
    public void IntegerTranslationPreservesShapeAndPhase() => Gen.Select(Gen.SByte, Gen.SByte, Gen.Byte, Gen.Byte).Sample(static (dx, dy, xs, ys) =>
    {
        const float halfPixel = 0.5F;
        var scale = xs + 1;
        var matrix = new Matrix3x2(scale, -1, 1, -scale, (float)xs / GlyphMaskPlacement.PixelSteps, -(float)ys / GlyphMaskPlacement.PixelSteps);
        foreach (var hint in Enum.GetValues<PdfTextHinting>())
        {
            if (!GlyphMaskPlacement.TryCreate(matrix, hint, out var a)
                || !GlyphMaskPlacement.TryCreate(matrix * Matrix3x2.CreateTranslation(dx, dy), hint, out var b))
            {
                return false;
            }

            // Whole-pixel rounding at exact halves uses ties-to-even, so compare indices against each absolute position.
            var x = b.OriginX + ((float)b.SubX / GlyphMaskPlacement.PixelSteps);
            var y = b.OriginY + ((float)b.SubY / GlyphMaskPlacement.PixelSteps);
            if (Math.Abs(x - matrix.M31 - dx) > halfPixel || Math.Abs(y - matrix.M32 - dy) > halfPixel || a.A != b.A || a.D != b.D
                || MathF.ScaleB(a.A, -a.Shift) - scale is not 0 || MathF.ScaleB(a.D, -a.Shift) + scale is not 0)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Nonfinite matrices, zero-sized outlines and excessively distant positions do not produce a key.</summary>
    [Test]
    public void InvalidPlacementsAreRejected() => Gen.Byte.Sample(static seed =>
    {
        Matrix3x2[] invalid = [default, new(1, 0, 0, 1, float.NaN, seed), new(1, 0, 0, 1, seed, float.PositiveInfinity),
            new(1, 0, 0, 1, float.MaxValue, seed), new(1, 0, 0, 1, seed, -float.MaxValue), new(1, float.NaN, 0, 1, seed, seed)];
        return Array.TrueForAll(invalid, static matrix => !GlyphMaskPlacement.TryCreate(matrix, PdfTextHinting.None, out _));
    });
}
