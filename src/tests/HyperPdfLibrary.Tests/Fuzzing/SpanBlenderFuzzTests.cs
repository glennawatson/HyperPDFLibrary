// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.Intrinsics;
using CsCheck;
using HyperPdfLibrary.Render.Managed.Raster;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks pixel blending and coverage products against independent per-channel integer arithmetic.</summary>
public sealed class SpanBlenderFuzzTests
{
    /// <summary>The number of bits in each colour channel.</summary>
    private const int Bits = 8;

    /// <summary>The longest test line, spanning several vectors and coverage runs.</summary>
    private const int LongLine = 64;

    /// <summary>Vector widths, one-pixel tails and constant-coverage runs produce the same composited pixels.</summary>
    [Test]
    public void EveryWidthMatchesChannels() => Gen.Select(Gen.UInt, Gen.UInt, Gen.Byte, Gen.Bool).Sample(static (background, foreground, coverage, opaque) =>
    {
        var under = Premultiply(background);
        var over = opaque ? foreground | 0xFF000000U : Premultiply(foreground);
        for (var width = 0; width <= LongLine; width++)
        {
            var mask = new byte[width];
            var originals = new uint[width];
            var sources = new uint[width];
            for (var i = 0; i < width; i++)
            {
                mask[i] = ((i / Vector256<uint>.Count) % 0x03) switch { 0 => (byte)0, 1 => byte.MaxValue, _ => coverage };
                originals[i] = Premultiply(under ^ (uint)i);
                sources[i] = (i & 1) == 0 ? over : foreground | 0xFF000000U;
            }

            var solid = originals.ToArray();
            SpanBlender.Solid(solid, mask, over);
            foreach (var narrow in new[] { false, true })
            {
                foreach (var wide in new[] { false, true })
                {
                    var each = originals.ToArray();
                    var shaded = originals.ToArray();
                    var uniform = originals.ToArray();
                    var product = mask.ToArray();
                    var clip = mask.AsEnumerable().Reverse().ToArray();
                    SpanBlender.SolidEach(each, mask, over, narrow, wide);
                    SpanBlender.Over(uniform, over, narrow, wide);
                    SpanBlender.Shaded(shaded, mask, sources, narrow);
                    SpanBlender.Multiply(product, clip, narrow);
                    for (var i = 0; i < width; i++)
                    {
                        if (solid[i] != Composite(originals[i], over, mask[i]) || each[i] != solid[i]
                            || shaded[i] != Composite(originals[i], sources[i], mask[i]) || uniform[i] != Composite(originals[i], over, byte.MaxValue)
                            || product[i] != Channel(mask[i], clip[i]))
                        {
                            return false;
                        }
                    }
                }
            }
        }

        return true;
    });

    /// <summary>Premultiplies a straight-alpha colour.</summary>
    /// <param name="pixel">The straight-alpha pixel.</param>
    /// <returns>The premultiplied pixel.</returns>
    private static uint Premultiply(uint pixel) => (pixel & 0xFF000000U) | (Scale(pixel, pixel >> (Bits * 0x03)) & 0xFFFFFFU);

    /// <summary>Blends one covered premultiplied colour over another.</summary>
    /// <param name="under">The destination.</param>
    /// <param name="over">The source.</param>
    /// <param name="coverage">The coverage of the source.</param>
    /// <returns>The composited pixel.</returns>
    private static uint Composite(uint under, uint over, byte coverage)
    {
        var source = Scale(over, coverage);
        return source + Scale(under, byte.MaxValue - (source >> (Bits * 0x03)));
    }

    /// <summary>Scales each channel independently, without pairwise or vector arithmetic.</summary>
    /// <param name="value">The packed channels.</param>
    /// <param name="fraction">The opacity.</param>
    /// <returns>The scaled channels.</returns>
    private static uint Scale(uint value, uint fraction)
    {
        var result = 0U;
        for (var shift = 0; shift < sizeof(uint) * Bits; shift += Bits)
        {
            result |= Channel((value >> shift) & byte.MaxValue, fraction) << shift;
        }

        return result;
    }

    /// <summary>Rounds the product of two normalized bytes to the nearest byte.</summary>
    /// <param name="value">A channel.</param>
    /// <param name="fraction">The scale.</param>
    /// <returns>The product.</returns>
    private static uint Channel(uint value, uint fraction) => ((value * fraction) + (byte.MaxValue / 0x02)) / byte.MaxValue;
}
