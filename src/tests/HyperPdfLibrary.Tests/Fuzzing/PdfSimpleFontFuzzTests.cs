// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.CMaps;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks single-byte text lookup, outline spacing and fallback behaviour using deterministic glyph metrics.</summary>
public sealed class PdfSimpleFontFuzzTests
{
    /// <summary>A missing substitute glyph uses the document's character matcher, while an explicit ToUnicode entry overrides its glyph name.</summary>
    /// <param name="cancellationToken">Cancels document access.</param>
    [Test]
    public void MissingGlyphUsesCharacterFace(CancellationToken cancellationToken) => Gen.Byte.Sample(seed =>
    {
        using var store = FixTestHelpers.Store();
        var provider = new SystemFontMatcherFuzzTests.Provider { Character = new("Fallback") };
        store.Context = new(null, new(new() { Fonts = provider }), cancellationToken);
        var dictionary = new PdfDictionary(store);
        using var face = new SubstituteFace(new SystemFontMatcherFuzzTests.Face("Selected"), false);
        var scalar = 1 + (seed % byte.MaxValue);
        var texts = new string?[byte.MaxValue + 1];
        texts[1] = char.ConvertFromUtf32(scalar);
        var glyphs = new int[texts.Length];
        glyphs[1] = -1;
        var map = ToUnicodeMap.Parse("1 beginbfchar <01> <0042> endbfchar"u8);
        var font = new PdfSimpleFont(dictionary, new(face, glyphs, texts, new float[texts.Length], map, default, PuaRemap.None), PdfFontResources.For(dictionary));
        Span<char> output = stackalloc char[1];
        var path = font.GetOutline(1);
        return path is { IsEmpty: false } && FuzzInputs.Near(path.Bounds.Width, scalar) && font.GetUnicode(1, output) == 1 && output[0] == 'B'
            && font.GetUnicode(1, []) == 0 && font.GetUnicode(0, output) == 0;
    });

    /// <summary>Wide outlines scale, narrow outlines centre, and matching widths leave the original bounds unchanged.</summary>
    [Test]
    public void SubstituteOutlinesFitDeclaredWidths() => Gen.Byte.Sample(static seed =>
    {
        const float units = 1000;
        var id = sizeof(uint) + (seed % 0x40);
        using var face = new SubstituteFace(new SystemFontMatcherFuzzTests.Face("Test"), false);
        foreach (var width in new[] { 0F, id / (float)sizeof(ushort), id, id + id, id + (id / units) })
        {
            var widths = new float[byte.MaxValue + 1];
            widths[1] = width / units;
            var glyphs = new int[widths.Length];
            glyphs[0] = -1;
            glyphs[1] = id;
            var texts = new string?[widths.Length];
            texts[1] = char.ConvertFromUtf32(0x10000 + seed);
            var font = new PdfSimpleFont(new(null), new(face, glyphs, texts, widths, null, new(1, -1, true, true), PuaRemap.None), new());
            var left = width > id + 1 ? (width - id) / sizeof(ushort) : 0;
            var span = width > 0 && width < id ? width : id;
            var chars = new char[sizeof(ushort)];
            if (!ReferenceEquals(font.Source, face) || !font.IsBold || font.Ascent is not 1 || font.Descent is not -1
                || font.ReadCode([], out var empty) != 0 || empty != 0 || font.ReadCode([seed, 1], out var code) != 1 || code != seed
                || !FuzzInputs.Near(font.GetWidth(1), widths[1]) || font.GetWidth(-1) is not 0 || font.GetGlyph(-1) != -1 || font.GetGlyph(1) != id
                || font.GetOutline(0) is not null || font.GetOutline(-1) is not null || font.GetOutline(1) is not { } path
                || !FuzzInputs.Near(path.Bounds.Left, left) || !FuzzInputs.Near(path.Bounds.Right, left + span)
                || !ReferenceEquals(path, font.GetOutline(1)) || font.GetUnicode(1, chars.AsSpan(0, 1)) != 0 || font.GetUnicode(int.MaxValue, chars) != 0
                || font.GetUnicode(1, chars) != chars.Length || !chars.AsSpan().SequenceEqual(texts[1]))
            {
                return false;
            }
        }

        return true;
    });
}
