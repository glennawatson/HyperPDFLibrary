// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks alpha composition, mode symmetries and the opaque fast path of managed blending.</summary>
public sealed class BlendModesFuzzTests
{
    /// <summary>Opaque alpha in a packed BGRA pixel.</summary>
    private const uint Opaque = 0xFF000000U;

    /// <summary>Every blend mode preserves the transparent source and backdrop identities and agrees across drawing paths.</summary>
    [Test]
    public void TransparentAndOpaqueIdentities() => Gen.Select(Gen.UInt, Gen.Byte).Sample(static (rgb, coverage) =>
    {
        uint[] palette = [Opaque, uint.MaxValue, 0xFF808080U, 0xFF00FF00U, 0xFF0000FFU, 0xFF220011U, Opaque | rgb];
        foreach (var mode in Enum.GetValues<PdfBlendMode>())
        {
            foreach (var source in palette)
            {
                foreach (var backdrop in palette)
                {
                    uint[] pixels = [backdrop, backdrop, backdrop, 0];
                    BlendModes.Apply(mode, pixels, [0, byte.MaxValue, coverage, byte.MaxValue], [source, source, source, source]);
                    if (pixels[0] != backdrop || pixels[1] != BlendModes.Blend(mode, source, backdrop) || pixels[1] != BlendModes.BlendOpaque(mode, source, backdrop)
                        || pixels[0x02] != BlendModes.Blend(mode, SpanBlender.Scale(source, coverage), backdrop) || pixels[^1] != source
                        || BlendModes.Blend(mode, 0, backdrop) != backdrop)
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    });

    /// <summary>Source and backdrop are interchangeable for the symmetric modes; hard light reverses overlay.</summary>
    [Test]
    public void SymmetricModesCommute() => Gen.Select(Gen.UInt, Gen.UInt).Sample(static (a, b) =>
    {
        var left = a | Opaque;
        var right = b | Opaque;
        PdfBlendMode[] symmetric = [PdfBlendMode.Darken, PdfBlendMode.Lighten, PdfBlendMode.Multiply, PdfBlendMode.Screen, PdfBlendMode.Difference, PdfBlendMode.Exclusion];
        return Array.TrueForAll(symmetric, mode => BlendModes.BlendOpaque(mode, left, right) == BlendModes.BlendOpaque(mode, right, left))
            && BlendModes.BlendOpaque(PdfBlendMode.HardLight, left, right) == BlendModes.BlendOpaque(PdfBlendMode.Overlay, right, left)
            && BlendModes.BlendOpaque(PdfBlendMode.Normal, left, right) == left;
    });
}
