// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts.Data;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks numeric, named, compound and suffixed Adobe glyph names.</summary>
public sealed class GlyphListFuzzTests
{
    /// <summary>The largest Unicode scalar.</summary>
    private const int LastScalar = 0x10FFFF;

    /// <summary>The number of UTF-16 units available for a composite name.</summary>
    private const int BufferSize = 16;

    /// <summary>A numeric name decodes to exactly its scalar; surrogates, oversized scalars and short buffers are rejected.</summary>
    [Test]
    public void NumericNamesDecodeAsUnicodeScalars() => Gen.Int[0, LastScalar + 1].Sample(static code =>
    {
        var name = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"u{code:X4}.alt"));
        Span<char> buffer = stackalloc char[BufferSize];
        var success = GlyphList.TryGetUnicode(name, buffer, out var written);
        return Rune.TryCreate(code, out var expected)
            ? success && buffer[..written].SequenceEqual(expected.ToString())
                && GlyphList.TryGetCodePoint(name, out var scalar) && scalar == code
                && !GlyphList.TryGetUnicode(name, buffer[..(written - 1)], out written) && written == 0
            : !success && written == 0 && !GlyphList.TryGetCodePoint(name, out _);
    });

    /// <summary>Listed and numeric components concatenate, but a too-small destination never reports a partial result.</summary>
    [Test]
    public void ComponentsKeepTheirOrder() => Gen.Int['A', 'Z'].Sample(static letter =>
    {
        var name = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"_A__uni{letter:X4}00DF_u1F600.alt"));
        Span<char> buffer = stackalloc char[BufferSize];
        var text = $"A{(char)letter}ß😀";
        return GlyphList.TryGetUnicode(name, buffer, out var length) && buffer[..length].SequenceEqual(text)
            && !GlyphList.TryGetCodePoint(name, out _) && !GlyphList.TryGetUnicode(name, buffer[..1], out var shortCount) && shortCount == 0
            && GlyphList.TryGetName(letter, out var preferred) && GlyphList.TryGetCodePoint(preferred, out var code) && code == letter
            && GlyphList.TryGetDingbatsCodePoint("a1"u8, out var dingbat) && dingbat != 0 && !GlyphList.TryGetDingbatsCodePoint(name, out _)
            && !GlyphList.TryGetName(LastScalar, out _) && !GlyphList.TryGetName(0, out _);
    });

    /// <summary>Malformed hexadecimal names are not accepted as UTF-16, even with space in the destination.</summary>
    [Test]
    public void InvalidNamesHaveNoText() => Gen.OneOf("u123", "u1234567", "v0000", "uZ123", "u110000", "uD801", "uniD800", "uni000Z", "uni123", ".alt").Sample(static value =>
    {
        Span<char> output = stackalloc char[BufferSize];
        var name = Encoding.ASCII.GetBytes(value);
        return !GlyphList.TryGetUnicode(name, output, out var length) && length == 0 && !GlyphList.TryGetCodePoint(name, out _)
            && !GlyphList.TryGetUnicode("A"u8, [], out length) && length == 0;
    });
}
