// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.Tests.Media;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks straight-alpha frame pixels when a textured triangle is drawn over transparent black.</summary>
public sealed class U3dCanvasFuzzTests
{
    /// <summary>The side of a frame with an interior sample at the first pixel.</summary>
    private const int Side = 8;

    /// <summary>The fourth channel of an RGBA pixel.</summary>
    private const int Alpha = 3;

    /// <summary>A covered pixel keeps the incoming texture colour with its alpha, even over a transparent destination.</summary>
    [Test]
    public void TextureAlphaSurvivesDrawingOnTransparentBackground() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (red, alpha) =>
        {
            foreach (var decoded in new[] { true, false })
            {
                using var canvas = new U3dCanvas(Side, Side, Vector4.Zero);
                var style = U3dSurfaceStyle.Default with { Texture = new("Sample", 1, 1, decoded ? [red, 0, 0, alpha] : []) };
                var a = new U3dRasterVertex(new(-1, 1, 0, 1), Vector3.One, Vector2.Zero);
                var b = a with { Clip = new(1, 1, 0, 1) };
                var c = a with { Clip = new(-1, -1, 0, 1) };
                ((IU3dTriangleTarget)canvas).Fill(a, b, c, style, U3dTestScenes.BothSides);
                var expectedRed = decoded ? red : byte.MaxValue;
                if (decoded && alpha == 0)
                {
                    expectedRed = 0;
                }

                if (canvas.Drawn != 1 || canvas.Pixels[0] != expectedRed || canvas.Pixels[Alpha] != (decoded ? alpha : byte.MaxValue))
                {
                    return false;
                }
            }

            return true;
        });
}
