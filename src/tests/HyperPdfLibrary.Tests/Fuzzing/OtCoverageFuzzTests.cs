// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares both coverage formats to the ordered glyphs they describe.</summary>
public sealed class OtCoverageFuzzTests
{
    /// <summary>List and range coverage return the same index, and incomplete records never create a glyph zero.</summary>
    [Test]
    public void CoverageContainsOnlyCompleteGlyphs() => Gen.Byte.Sample(static seed =>
    {
        const int ranges = 2;
        int[] glyphs = [seed, seed + 1, seed + 0x04, seed + 0x05];
        var list = Words([1, glyphs.Length, .. glyphs]);
        var range = Words(ranges, ranges, glyphs[0], glyphs[1], 0, glyphs[^ranges], glyphs[^1], ranges);
        for (var glyph = seed - 1; glyph <= glyphs[^1] + 1; glyph++)
        {
            var expected = Array.IndexOf(glyphs, glyph);
            if (OtCoverage.IndexOf(list, 1, glyph) != expected || OtCoverage.IndexOf(range, 1, glyph) != expected)
            {
                return false;
            }
        }

        const int cut = 1 + sizeof(uint);
        return OtCoverage.IndexOf(list.AsSpan(0, cut), 1, 0) == -1 && OtCoverage.IndexOf(range.AsSpan(0, cut), 1, 0) == -1
            && OtCoverage.IndexOf(list, 0, seed) == -1 && OtCoverage.IndexOf(list, list.Length, seed) == -1 && OtCoverage.IndexOf(Words(0), 1, seed) == -1;
    });

    /// <summary>Places a table of unsigned big-endian words at offset one.</summary>
    /// <param name="words">The header and records.</param>
    /// <returns>The layout bytes.</returns>
    internal static byte[] Words(params int[] words)
    {
        var data = new byte[1 + (words.Length * sizeof(ushort))];
        for (var i = 0; i < words.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(1 + (i * sizeof(ushort))), (ushort)words[i]);
        }

        return data;
    }
}
