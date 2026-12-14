// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Fonts.CMaps;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how PDF/A font validation reads character codes and selects a CID or its fallback glyph.</summary>
public sealed class PdfACidCodesFuzzTests
{
    /// <summary>The number of values in a byte.</summary>
    private const int ByteValues = 256;

    /// <summary>Identity maps preserve complete two-byte codes and consume no more than the bytes in the string.</summary>
    [Test]
    public void IdentityConsumesOneCharacter() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (first, second) =>
        {
            const int pairLength = 2;
            var reader = PdfACidCodes.IdentityCodes;
            var expected = (first * ByteValues) + second;
            return reader.ReadCode([first, second], out var code) == pairLength && code == expected
                && reader.ReadCode([first], out _) == 1 && reader.ToCid(code) == expected
                && reader.ContainsCode(code) == (expected != 0) && !reader.ContainsCode(0);
        });

    /// <summary>When no range matches, a reader returns code zero without consuming more bytes than the input holds.</summary>
    [Test]
    public void UnmatchedPrefixesStayWithinTheInput() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var empty = PdfACidCodes.FromContent(new());
            var consumed = empty.ReadCode(bytes, out var code);
            const int maximumLength = 5;
            if (code != 0 || consumed != Math.Min(bytes.Length, maximumLength))
            {
                return false;
            }

            var content = new CMapContent();
            content.Codespaces.Add(new(1, byte.MaxValue, 0));
            content.Codespaces.Add(new(1, 1, 1));
            var map = PdfACidCodes.FromContent(content);
            return map.ReadCode([0], out var below) == 1 && below == 0
                && map.ReadCode([byte.MaxValue], out var above) == 1 && above == 0;
        });

    /// <summary>A single-byte range before a longer range must not hide a valid three-byte character.</summary>
    [Test]
    public void MixedLengthCodesDoNotDependOnDeclarationOrder() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (middle, last, shortFirst) =>
        {
            const int length = 3;
            const byte first = 0x80;
            const uint low = 0x800000;
            const uint high = 0x80FFFF;
            var single = new CodespaceRange(1, 0, first - 1);
            var triple = new CodespaceRange(length, low, high);
            var content = new CMapContent();
            content.Codespaces.Add(shortFirst ? single : triple);
            content.Codespaces.Add(shortFirst ? triple : single);
            var map = PdfACidCodes.FromContent(content);
            var used = map.ReadCode([first, middle, last], out var code);
            return used == length && code == (first * ByteValues * ByteValues) + (middle * ByteValues) + last
                && map.ReadCode([first], out _) == 1;
        });

    /// <summary>A damaged range ends veraPDF's partial-match search without discarding earlier matching prefixes.</summary>
    [Test]
    public void InvalidRangesStopOnlyThePartialSearch() =>
        Gen.Byte.Sample(static last =>
        {
            const int pairLength = 2;
            var damaged = new CodespaceRange(1, byte.MaxValue, 0);
            var pair = new CodespaceRange(pairLength, 0x8000, 0x80FF);
            var first = new CMapContent();
            first.Codespaces.Add(damaged);
            first.Codespaces.Add(pair);
            var second = new CMapContent();
            second.Codespaces.Add(pair);
            second.Codespaces.Add(damaged);
            byte[] input = [0x80, last];
            return PdfACidCodes.FromContent(first).ReadCode(input, out var missing) == 1 && missing == 0
                && PdfACidCodes.FromContent(second).ReadCode(input, out var found) == pairLength && found == 0x8000 + last;
        });

    /// <summary>Ordinary CID ranges advance one glyph per character; a notdef range uses the same fallback for the entire range.</summary>
    [Test]
    public void NotdefRangeUsesOneFallbackGlyph() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (code, glyph, fallback) =>
        {
            var content = new CMapContent();
            content.Cids.Add(0, byte.MaxValue, glyph);
            content.Notdefs.Add(0, (ByteValues * ByteValues) - 1, fallback);
            var map = PdfACidCodes.FromContent(content);
            return map.ContainsCode(code) && map.ToCid(code) == glyph + code
                && map.ContainsCode(ByteValues + code) && map.ToCid(ByteValues + code) == fallback
                && !map.ContainsCode(-1) && map.ToCid(-1) == 0;
        });
}
