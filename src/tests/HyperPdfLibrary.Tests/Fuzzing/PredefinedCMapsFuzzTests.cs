// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks predefined CMap naming and packed CID ranges.</summary>
public sealed class PredefinedCMapsFuzzTests
{
    /// <summary>Gets the horizontal identity map name.</summary>
    private static ReadOnlySpan<byte> Horizontal => "Identity-H"u8;

    /// <summary>Gets the vertical identity map name.</summary>
    private static ReadOnlySpan<byte> Vertical => "Identity-V"u8;

    /// <summary>Unknown names preserve writing direction and identity code values without claiming a Unicode mapping.</summary>
    [Test]
    public void UnknownAndIdentityNames() => Gen.Byte.Sample(static seed =>
    {
        var resources = new PdfFontResources();
        var h = PredefinedCMaps.Get(resources, Horizontal);
        var v = PredefinedCMaps.Get(resources, Vertical);
        var unknown = PredefinedCMaps.Get(resources, "Unsupported-V"u8);
        return !h.IsVertical && v.IsVertical && unknown.IsVertical && unknown.Coding == CidCoding.Unknown && unknown.ToCid(seed) == seed && unknown.ToUnicode(seed, null) == 0
            && PredefinedCMaps.Get(resources, []).Coding == CidCoding.Unknown && !PredefinedCMaps.Get(resources, "Unknown"u8).IsVertical
            && PredefinedCMaps.Find(resources, [byte.MaxValue]) is null && PredefinedCMaps.Find(resources, new byte[byte.MaxValue]) is null
            && ReferenceEquals(h, PredefinedCMaps.Find(resources, Horizontal)) && ReferenceEquals(v, PredefinedCMaps.Find(resources, Vertical));
    });

    /// <summary>Packed ranges decode both CID deltas and the optional base map. Invalid counts, offsets and lengths must be rejected.</summary>
    [Test]
    public void PackedRangesAndParent() => Gen.Byte.Sample(static seed =>
    {
        var resources = new PdfFontResources();
        var start = (byte)(1 + (seed % 0x20));
        var cid = (byte)(1 + (seed % 0x30));
        var range = PredefinedCMaps.Parse(resources, [1, 0, 0, 0, 0, 1, 1, 0, 0x7F, 1, start, 1, (byte)(cid << 1)]);
        var child = PredefinedCMaps.Parse(resources, [1, 1, 0, 0, 0x0A, .. Vertical, 0, 0]);
        if (range.IsVertical || range.ToCid(start) != cid || range.ToCid(start + 1) != cid + 1 || !child.IsVertical || child.ToCid(start) != start)
        {
            return false;
        }

        byte[][] broken =
        [
            [0], [1, 0, 0, 0, 1, (byte)'X', 0, 0], [1, 0, 0, 0, 0, 1, 0], [1, 0, 0, 0, 0, 1, 0x05],
            [1, 0, 0, 0, 0, 0, 1], [1, 0, 0, 0, 0, 0, 1, start, 0, 1],
            [1, 0, 0, 0, 0, 0, 1, 0xFF, 0xFF, 0xFF, 0xFF, 0x0F, 1, 0],
            [1, 0, 0, 0, 0, 0, 0x02, 0, 0, 0xFE, 0xFF, 0xFF, 0xFF, 0x0F, 1, 0, 0],
        ];
        foreach (var packed in broken)
        {
            try
            {
                _ = PredefinedCMaps.Parse(resources, packed);
                return false;
            }
            catch (PdfException)
            {
                // A malformed map must not replace either identity map.
                if (PredefinedCMaps.Get(resources, Horizontal).ToCid(start) != start)
                {
                    return false;
                }
            }
        }

        return true;
    });
}
