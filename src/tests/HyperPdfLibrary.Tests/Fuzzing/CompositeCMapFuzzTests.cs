// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.CMaps;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the Unicode meaning of codes for each character collection and coding scheme.</summary>
public sealed class CompositeCMapFuzzTests
{
    /// <summary>UTF-16 accepts valid surrogate pairs, UCS-2 only single BMP scalars and UTF-32 only scalar values.</summary>
    [Test]
    public void UnicodeCodingsRejectInvalidScalars() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, vertical) =>
    {
        var identity = vertical ? CMap.IdentityV : CMap.IdentityH;
        var selected = new CompositeCMap(identity, CidCoding.Utf16, CjkScript.Korean);
        var ucs = new CompositeCMap(identity, CidCoding.Ucs2, CjkScript.None);
        var utf32 = new CompositeCMap(identity, CidCoding.Utf32, CjkScript.None);
        var high = (char)(0xD800 + seed);
        var low = (char)(0xDC00 + seed);
        var scalar = char.ConvertToUtf32(high, low);
        var packed = (high << 0x10) | low;
        foreach (var code in new[] { -1, 0, seed + 1, high, low, scalar, packed, 0x110000, (high << 0x10) | seed })
        {
            var bmp = code is > 0 and <= char.MaxValue && Rune.IsValid(code) ? code : 0;
            if (ucs.ToUnicode(code, null) != bmp || utf32.ToUnicode(code, null) != (Rune.IsValid(code) ? code : 0)
                || selected.ToUnicode(code, null) != (code == packed ? scalar : bmp))
            {
                return false;
            }
        }

        return selected.IsVertical == vertical && selected.Collection == CjkScript.Korean && selected.Coding == CidCoding.Utf16 && selected.ToCid(seed) == seed;
    });

    /// <summary>Native character codes are first translated to CIDs, whereas CID codes index the collection directly.</summary>
    [Test]
    public void NativeCodesGoThroughTheCMap() => Gen.Byte.Sample(static seed =>
    {
        var map = CMap.Parse("begincidchar <01> 2 endcidchar"u8);
        var table = new CidToUnicodeTable([(char)0, (char)(seed + 1), (char)(seed + sizeof(ushort))], []);
        var native = new CompositeCMap(map, CidCoding.Native, CjkScript.Japanese);
        var cid = new CompositeCMap(map, CidCoding.Cid, CjkScript.Japanese);
        var unknown = new CompositeCMap(map, CidCoding.Unknown, CjkScript.None);
        return native.ToUnicode(1, table) == seed + sizeof(ushort) && cid.ToUnicode(1, table) == seed + 1 && unknown.ToUnicode(1, table) == 0
            && native.ToUnicode(1, null) == 0 && cid.ToUnicode(1, null) == 0;
    });
}
