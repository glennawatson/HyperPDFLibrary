// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the independent sources of width, Unicode text and drawing commands in a Type 3 font.</summary>
public sealed class Type3FontFuzzTests
{
    /// <summary>Encoding names remain readable without a CharProcs dictionary. ToUnicode overrides a name without changing its width or procedure.</summary>
    [Test]
    public void GlyphWidthTextAndProcedure() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (code, hasMap, hasProcs) =>
    {
        using var store = FixTestHelpers.Store();
        var resources = new PdfFontResources();
        var dictionary = new PdfDictionary(store);
        var encoding = new PdfDictionary(store);
        var name = store.Names.Intern("A"u8);
        encoding.Set(KnownName.Differences, FixTestHelpers.Array(store, PdfValue.FromInteger(code), PdfValue.FromName(name)));
        dictionary.Set(KnownName.Encoding, PdfValue.FromDictionary(encoding));
        var scope = new PdfDictionary(store);
        dictionary.Set(KnownName.Resources, PdfValue.FromDictionary(scope));
        dictionary.Set(KnownName.FirstChar, PdfValue.FromInteger(code));
        dictionary.Set(KnownName.Widths, FixTestHelpers.Numbers(1, 1));
        dictionary.Set(KnownName.FontMatrix, FixTestHelpers.Numbers(1, 0, 0, 1, code, 0));
        var stream = new PdfStream(new(store), "1 0 d0"u8.ToArray());
        if (hasProcs)
        {
            var procedures = new PdfDictionary(store);
            procedures.Set(store.Names.Intern("unused"u8), PdfValue.FromInteger(1));
            procedures.Set(name, PdfValue.FromStream(stream));
            dictionary.Set(KnownName.CharProcs, PdfValue.FromDictionary(procedures));
        }

        if (hasMap)
        {
            var map = $"1 beginbfchar <{code:X2}> <00660069> endbfchar";
            dictionary.Set(KnownName.ToUnicode, PdfValue.FromStream(new(new(store), Encoding.ASCII.GetBytes(map))));
        }

        var font = new Type3Font(dictionary, resources);
        Span<char> text = new char[PdfFont.MaxUnicodeLength];
        var written = font.GetUnicode(code, text);
        return text[..written].SequenceEqual(hasMap ? "fi" : "A") && font.IsType3 && !font.IsVertical && ReferenceEquals(scope, font.Resources)
            && FuzzInputs.Near(font.GetWidth(code), 1) && font.FontMatrix == Matrix3x2.CreateTranslation(code, 0) && font.GetOutline(code) is null
            && ReferenceEquals(font.GetCharProc(code), hasProcs ? stream : null) && font.ReadCode([code, 0], out var read) == 1 && read == code
            && font.GetUnicode(code, []) == 0 && font.GetUnicode(-1, text) == 0 && font.GetCharProc(-1) is null;
    });

    /// <summary>Empty fonts and incomplete matrices use the default scale and no glyphs. Invalid first codes do not index the width array.</summary>
    [Test]
    public void MissingFontFields() => Gen.Byte.Sample(static seed =>
    {
        const float defaultScale = 0.001F;
        var dictionary = new PdfDictionary(null);
        var resources = new PdfFontResources();
        foreach (var first in new[] { 0, -1, seed + byte.MaxValue + 1 })
        {
            dictionary.Set(KnownName.FirstChar, PdfValue.FromInteger(first));
            var font = new Type3Font(dictionary, resources);
            if (font.Resources is not null || font.FontMatrix != Matrix3x2.CreateScale(defaultScale) || font.GetWidth(-1) != 0
                || font.ReadCode([], out var code) != 0 || code != 0 || font.GetCharProc(seed) is not null || font.GetUnicode(seed, []) != 0)
            {
                return false;
            }

            dictionary.Set(KnownName.FontMatrix, FixTestHelpers.Numbers(seed));
        }

        return true;
    });
}
