// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks simple font encodings and the glyph names overriding a range of their byte codes.</summary>
public sealed class SimpleEncodingFuzzTests
{
    /// <summary>Symbol fonts preserve their own encoding; other named encodings follow the font's embedding and subtype.</summary>
    [Test]
    public void NamedAndAbsentEncoding() => Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (embedded, trueType, symbolic, symbolName) =>
    {
        using var store = FixTestHelpers.Store();
        foreach (var initial in new[] { FontEncoding.None, FontEncoding.Standard, FontEncoding.Symbol, FontEncoding.ZapfDingbats })
        {
            var font = new PdfDictionary(store);
            var settings = new EncodingSettings(initial, embedded, trueType, symbolic, symbolName);
            var absent = SimpleEncoding.Read(font, settings);
            var symbol = trueType ? FontEncoding.None : FontEncoding.Symbol;
            var fallback = !embedded && initial == FontEncoding.None ? FontEncoding.WinAnsi : initial;
            var expected = symbolName ? symbol : fallback;
            if (absent.Base != expected || absent.Differences is not null)
            {
                return false;
            }

            foreach (var name in new[] { "WinAnsiEncoding", "MacRomanEncoding", "MacExpertEncoding", "PDFDocEncoding", "NotAnEncoding" })
            {
                var declared = name switch
                {
                    "WinAnsiEncoding" or "MacExpertEncoding" => FontEncoding.WinAnsi,
                    "MacRomanEncoding" => FontEncoding.MacRoman,
                    "PDFDocEncoding" => FontEncoding.PdfDoc,
                    _ => initial,
                };
                font.Set(KnownName.Encoding, PdfValue.FromName(store.Names.Intern(Encoding.ASCII.GetBytes(name))));
                var read = SimpleEncoding.Read(font, settings);
                if (symbolic && symbolName)
                {
                    declared = trueType ? initial : FontEncoding.Symbol;
                }

                expected = initial is FontEncoding.ZapfDingbats or FontEncoding.Symbol ? initial : declared;
                if (read.Base != expected)
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>Malformed differences leave later valid names usable. Every returned name matches its identifier.</summary>
    [Test]
    public void DifferencesOverrideOneCode() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (code, trueType, embedded) =>
    {
        using var store = FixTestHelpers.Store();
        var font = new PdfDictionary(store);
        var entries = new PdfDictionary(store);
        var settings = new EncodingSettings(FontEncoding.None, embedded, trueType, false, false);
        var detached = new PdfDictionary(null);
        detached.Set(KnownName.Encoding, PdfValue.FromInteger(code));
        if (SimpleEncoding.Read(detached, settings).Base != FontEncoding.None)
        {
            return false;
        }

        font.Set(KnownName.Encoding, PdfValue.FromBoolean(false));
        if (SimpleEncoding.Read(font, settings).Base != FontEncoding.None)
        {
            return false;
        }

        font.Set(KnownName.Encoding, PdfValue.FromDictionary(entries));
        var absent = SimpleEncoding.Read(font, settings);
        var standard = trueType || !embedded ? FontEncoding.Standard : FontEncoding.None;
        if (absent.Base != standard || absent.Differences is not null)
        {
            return false;
        }

        var name = PdfValue.FromName(store.Names.Intern("A"u8));
        entries.Set(KnownName.Differences, FixTestHelpers.Array(PdfValue.FromBoolean(false), PdfValue.FromInteger(-1), name, PdfValue.FromInteger(code), name));
        foreach (var baseName in new[] { "MacExpertEncoding", "Unsupported" })
        {
            entries.Set(KnownName.BaseEncoding, PdfValue.FromName(store.Names.Intern(Encoding.ASCII.GetBytes(baseName))));
            var encoding = SimpleEncoding.Read(font, settings);
            var other = (byte)~code;
            var expert = trueType ? FontEncoding.WinAnsi : FontEncoding.MacExpert;
            var expected = baseName == "Unsupported" ? standard : expert;
            if (encoding.Base != expected || !encoding.GetName(code).SequenceEqual("A"u8) || encoding.GetNameId(code) != GlyphNames.Find("A"u8)
                || encoding.GetNameId(other) != GlyphNames.Find(encoding.GetName(other)) || !encoding.GetName(-1).IsEmpty || encoding.GetNameId(-1) != GlyphNames.NoName)
            {
                return false;
            }
        }

        return SimpleEncoding.Read(font, settings with { Initial = FontEncoding.Symbol }).Base == FontEncoding.Symbol;
    });
}
