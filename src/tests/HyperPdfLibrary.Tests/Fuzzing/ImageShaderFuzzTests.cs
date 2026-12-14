// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Render.Managed.Images;
using HyperPdfLibrary.Render.Managed.Pictures;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks image tiling and interpolation through a recorded paint operation.</summary>
public sealed class ImageShaderFuzzTests
{
    /// <summary>The source side in pixels.</summary>
    private const int Side = 2;

    /// <summary>The output includes pixels on all four sides of the source.</summary>
    private const int Tile = 5;

    /// <summary>Half a pixel, for sampling between four centres.</summary>
    private const float Half = 0.5F;

    /// <summary>Each axis independently extends, repeats, reflects or clears the pixels beyond its edge.</summary>
    [Test]
    public void TiledPicturesMatchSourceSamples() => Gen.Byte.Array[Side * Side].Sample(static levels =>
    {
        using var image = new ManagedRenderImage(Side, Side, ImagePixelKind.Gray, levels, Side);
        var backend = new ManagedRenderBackend();
        using var session = (ManagedDrawingSession)backend.GetDrawingSession();
        foreach (var horizontal in Enum.GetValues<PdfShaderTileMode>())
        {
            foreach (var vertical in Enum.GetValues<PdfShaderTileMode>())
            {
                foreach (var smooth in new[] { false, true })
                {
                    var origin = smooth ? 1 + Half : 1;
                    using var shader = (ManagedRenderShader)backend.CreateImageShader(image, horizontal, vertical, smooth, Matrix3x2.CreateTranslation(origin, origin));
                    var fill = new PictureOp(PictureOpKind.Paint, Matrix3x2.Identity) { Shader = shader, ShaderMatrix = Matrix3x2.Identity, Alpha = 1 };
                    using var picture = new ManagedPicture([fill], default) { Bounds = new(0, 0, Tile, Tile) };
                    var pixels = new uint[Tile * Tile];
                    var target = new PdfTileTarget(MemoryMarshal.AsBytes(pixels.AsSpan()), Tile, Tile, Tile * sizeof(uint));
                    if (!session.DrawPage(picture, null, Matrix3x2.Identity, target, false, true))
                    {
                        return false;
                    }

                    for (var y = 0; y < Tile; y++)
                    {
                        for (var x = 0; x < Tile; x++)
                        {
                            var actual = pixels[(y * Tile) + x];
                            var expected = Read(x - 1, y - 1);
                            if (smooth)
                            {
                                var upper = Middle(Read(x - Side, y - Side), Read(x - 1, y - Side));
                                var lower = Middle(Read(x - Side, y - 1), expected);
                                expected = Middle(upper, lower);
                            }

                            if (actual != expected)
                            {
                                return false;
                            }
                        }
                    }
                }

                uint Read(int x, int y)
                {
                    var col = Map(x, horizontal);
                    var row = Map(y, vertical);
                    return col < 0 || row < 0 ? 0U : 0xFF000000U | (levels[(row * Side) + col] * 0x010101U);
                }
            }
        }

        return true;
    });

    /// <summary>Absent images and non-finite coordinates paint nothing, while stencil coverage scales the tint.</summary>
    [Test]
    public void CoverageTintsAndInvalidSamples() => Gen.Byte.Sample(static alpha =>
    {
        var sampler = new ImageShader();
        uint[] run = [uint.MaxValue];
        sampler.Shade(0, 0, run);
        if (run[0] != 0)
        {
            return false;
        }

        using var mask = new ManagedRenderImage(1, 1, ImagePixelKind.Coverage, [alpha], 1);
        using var white = new ManagedRenderImage(1, 1, ImagePixelKind.Gray, [byte.MaxValue], 1);
        sampler.Set(mask, Matrix3x2.Identity, 0xFFFF0000U, byte.MaxValue, false);
        sampler.Shade(0, 0, run);
        if (run[0] != alpha * 0x01010000U)
        {
            return false;
        }

        sampler.Set(white, Matrix3x2.Identity, 0, alpha, false);
        sampler.Shade(0, 0, run);
        if (run[0] != alpha * 0x01010101U)
        {
            return false;
        }

        sampler.Set(white, Matrix3x2.CreateTranslation(float.NaN, 0), 0, byte.MaxValue, false);
        sampler.Shade(0, 0, run);
        return run[0] == 0;
    });

    /// <summary>Finds a source coordinate in the known two-pixel pattern.</summary>
    /// <param name="value">The image coordinate.</param>
    /// <param name="mode">The border rule.</param>
    /// <returns>The source coordinate or -1 outside a decal.</returns>
    private static int Map(int value, PdfShaderTileMode mode) => mode switch
    {
        PdfShaderTileMode.Clamp => Math.Clamp(value, 0, 1),
        PdfShaderTileMode.Repeat => value & 1,
        PdfShaderTileMode.Mirror => (value ^ (value >> 1)) & 1,
        _ => value is 0 or 1 ? value : -1,
    };

    /// <summary>Averages two premultiplied pixels, discarding fractional bytes.</summary>
    /// <param name="first">One neighbour.</param>
    /// <param name="second">The other neighbour.</param>
    /// <returns>The colour halfway between the neighbours.</returns>
    private static uint Middle(uint first, uint second) => (first & second) + (((first ^ second) & 0xFEFEFEFEU) >> 1);
}
