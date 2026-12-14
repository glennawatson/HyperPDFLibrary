// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts.CMaps;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks character map ranges with prefixes, surrogate pairs and short destinations.</summary>
public sealed class ToUnicodeMapFuzzTests
{
    /// <summary>The scalar encoded by D83D DE00.</summary>
    private const int FirstFace = 0x1F600;

    /// <summary>Incrementing a range changes only its last scalar and reports the number of units actually written.</summary>
    [Test]
    public void RangesIncrementTheLastScalar() => Gen.Byte.Sample(static offset =>
    {
        var map = ToUnicodeMap.Parse("beginbfrange <0000> <00FF> <0041D83DDE00> endbfrange beginbfchar <1000> /A <1001> <D800> endbfchar"u8);
        var buffer = new char[map.MaxLength];
        var expected = $"A{new Rune(FirstFace + offset)}";
        var fits = map.TryGetUnicode(offset, buffer, out var written) && buffer.AsSpan(0, written).SequenceEqual(expected);
        return fits && !map.TryGetCodePoint(offset, out _) && map.TryGetCodePoint(0x1000, out var latin) && latin == 'A'
            && !map.TryGetUnicode(offset, [], out written) && written == 0
            && !map.TryGetUnicode(offset, buffer.AsSpan(0, 1), out written) && written == 0
            && !map.TryGetUnicode(0, [], out written) && written == 0 && !map.TryGetCodePoint(0x1001, out _)
            && !map.TryGetCodePoint(-1, out _) && map.Count == 1 + 1 + 1;
    });

    /// <summary>Large offsets and surrogate scalar values yield replacement characters rather than wrapping.</summary>
    [Test]
    public void InvalidScalarOffsetsDoNotWrap() => Gen.Int['A', 'Z'].Sample(static letter =>
    {
        var definition = string.Create(CultureInfo.InvariantCulture, $"beginbfrange <00000000> <FFFFFFFF> <{letter:X4}> endbfrange");
        var map = ToUnicodeMap.Parse(Encoding.ASCII.GetBytes(definition));
        const int surrogate = 0xD800;
        return map.TryGetCodePoint(-1, out var wrapped) && wrapped == Rune.ReplacementChar.Value
            && map.TryGetCodePoint(surrogate - letter, out var invalid) && invalid == Rune.ReplacementChar.Value
            && map.TryGetCodePoint(1, out var next) && next == letter + 1;
    });
}
