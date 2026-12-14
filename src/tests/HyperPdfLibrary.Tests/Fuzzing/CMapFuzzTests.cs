// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.CMaps;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks code length selection, inherited CID values and notdef fallback for embedded maps.</summary>
public sealed class CMapFuzzTests
{
    /// <summary>The number of distinct values of one byte.</summary>
    private const int Radix = 256;

    /// <summary>Only increasing ranges with nonnegative destinations that fit the CID width are accepted.</summary>
    [Test]
    public void InvalidCidRangesAreRejected() => Gen.Byte.Sample(static seed =>
    {
        var hex = seed.ToString("X2", CultureInfo.InvariantCulture);
        foreach (var entry in new[] { $"<{hex}> <{hex}> -1", "<01> <00> 0", "<00> <01> 2147483647" })
        {
            try
            {
                _ = CMap.Parse(Encoding.ASCII.GetBytes($"begincidrange {entry} endcidrange"));
                return false;
            }
            catch (PdfException error) when (error.Error == PdfError.Format)
            {
                // The invalid CID range is not installed in the map.
            }
        }

        return CMap.Parse("beginnotdefrange <00> <FF> 2147483647 endnotdefrange"u8).ToCid(seed) == int.MaxValue;
    });

    /// <summary>A child overrides mapped CIDs before searching its parent's ranges and notdef entries.</summary>
    [Test]
    public void InheritedMappingsUseCidBeforeNotdef() => Gen.Byte.Sample(static first =>
    {
        var parent = CMap.Parse(Encoding.ASCII.GetBytes(string.Create(
            CultureInfo.InvariantCulture,
            $"begincodespacerange <00> <7F> endcodespacerange begincidrange <00> <02> {first} endcidrange beginnotdefrange <03> <05> {first + 1} endnotdefrange")));
        var child = CMap.Parse("/Parent usecmap /WMode 1 def begincidchar <00> 0 endcidchar beginnotdefchar <04> 0 endnotdefchar"u8, name => name.SequenceEqual("Parent"u8) ? parent : null);
        return !child.IsIdentity && child.IsVertical && child.WritingMode == 1 && child.ToCid(0) == 0 && child.ToCid(1) == first + 1
            && child.ToCid(0x03) == first + 1 && child.ToCid(0x04) == 0 && child.ToCid(-1) == 0
            && child.ReadCode([1, first], out var code) == 1 && code == 1;
    });

    /// <summary>Identity codes are big endian, and absent or partial codespaces use the documented fallback.</summary>
    [Test]
    public void PartialCodesConsumeOnlyAvailableBytes() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (first, last, vertical) =>
    {
        var identity = CMap.GetPredefined(vertical ? "Identity-V"u8 : "Identity-H"u8);
        var empty = CMap.Parse("/Missing usecmap"u8);
        var mixed = CMap.Parse("begincodespacerange <8140> <817F> <20> <2F> endcodespacerange"u8);
        return ReferenceEquals(identity, vertical ? CMap.IdentityV : CMap.IdentityH) && identity!.IsIdentity && identity.IsVertical == vertical
            && identity.ReadCode([first, last], out var code) == 1 + 1 && code == (first * Radix) + last && identity.ToCid(code) == code
            && empty.ReadCode([], out code) == 0 && code == 0 && empty.ReadCode([first, last], -1, out code) == 1 && code == first
            && mixed.ReadCode([0x81, 0x10], out code) == 1 + 1 && code == 0x8110 && mixed.ReadCode([0x81], out code) == 1 && code == 0x81
            && mixed.ReadCode([0xFF, last], out code) == 1 && code == byte.MaxValue && mixed.ReadCode([0x81, 0x60], out code) == 1 + 1 && code == 0x8160;
    });

    /// <summary>Resource-backed child maps consult their own cache and fall back to identity only when requested.</summary>
    [Test]
    public void ResourceLookupDistinguishesMissingAndInheritedMaps() => Gen.Byte.Sample(static code =>
    {
        var resources = new PdfFontResources();
        var empty = CMap.ParseWithResources("bogus"u8, resources);
        var missing = CMap.ParseWithResources("/uncached usecmap"u8, resources);
        var horizontal = CMap.ParseWithResources("/Identity-H usecmap"u8, resources);
        var parent = CMap.Create([], CodeRangeMap.Empty, CMap.IdentityV, 1);
        resources.CMaps.Cache["Local"] = new(parent, default, default);
        var cached = CMap.ParseWithResources("/Local usecmap"u8, resources);
        var bounded = new CodespaceRange(1, 0x40, 0x70);
        return cached.ToCid(code) == code && horizontal.ToCid(code) == code && empty.ToCid(code) == 0 && missing.ToCid(code) == 0
            && bounded.MatchesFirst(code) == (code is >= 0x40 and <= 0x70) && !bounded.MatchesFirst(0);
    });

    /// <summary>Only the structurally valid entries of a section contribute CIDs and Unicode text.</summary>
    [Test]
    public void DamagedEntriesDoNotHideFollowingSections() => Gen.Int['A', 'Z'].Sample(static code =>
    {
        var data = Encoding.ASCII.GetBytes(string.Create(
            CultureInfo.InvariantCulture,
            $"""
            /WMode def /WMode 1.5 def
            begincodespacerange <> <FF> <00> <> <00> <FFFF> endcodespacerange
            begincidchar <> 1 <0000000000> 1 <10> false <11> 2.5 endcidchar
            begincidrange <20> <> 1 endcidrange
            beginbfchar <> /A (a) (X) <10> /Missing <11> null <12> <> endbfchar
            beginbfrange <20> <21> [/Missing <{code:X4}> /Extra] <22> <23> [] endbfrange
            """));
        var parsed = CMap.Parse(data);
        var unicode = ToUnicodeMap.Parse(data);
        return parsed.WritingMode == 0 && parsed.ToCid(0x11) == 0 && unicode.TryGetCodePoint('a', out var value) && value == 'X'
            && !unicode.TryGetCodePoint(0x20, out _) && unicode.TryGetCodePoint(0x21, out value) && value == code;
    });
}
