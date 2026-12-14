// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Fonts;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the derived metrics of embedded and substituted simple fonts.</summary>
public sealed class SimpleFontLoaderFuzzTests
{
    /// <summary>A standard font's bold metric is available without a font descriptor.</summary>
    /// <param name="cancellationToken">Cancels loading the requested font.</param>
    [Test]
    public void StandardBoldNeedsNoDescriptor(CancellationToken cancellationToken) => Gen.Byte.Sample(seed =>
    {
        using var store = FixTestHelpers.Store();
        var dict = new PdfDictionary(store);
        dict.Add(KnownName.Widths, FixTestHelpers.Numbers(seed));
        foreach (var name in new[] { "Helvetica", "Helvetica-Bold" })
        {
            dict.Set(KnownName.BaseFont, PdfValue.FromName(store.Names.Intern(name)));
            if (SimpleFontLoader.Load(dict, false, cancellationToken).IsBold != (name == "Helvetica-Bold"))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Standard symbol fonts use their built-in character sets unless the descriptor specifies nonsymbolic text.</summary>
    /// <param name="cancellationToken">Cancels font loading.</param>
    [Test]
    public void StandardFontsRespectSymbolFlags(CancellationToken cancellationToken) => Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample((dingbats, symbolic, seed) =>
    {
        using var store = FixTestHelpers.Store();
        var dict = new PdfDictionary(store);
        dict.Add(KnownName.BaseFont, PdfValue.FromName(store.Names.Intern(dingbats ? "ZapfDingbats" : "Symbol")));
        var descriptor = new PdfDictionary(store);
        descriptor.Add(KnownName.Flags, PdfValue.FromInteger((int)(symbolic ? FontFlags.Symbolic : FontFlags.Nonsymbolic)));
        dict.Add(KnownName.FontDescriptor, PdfValue.FromDictionary(descriptor));
        dict.Add(KnownName.FirstChar, PdfValue.FromInteger('!'));
        dict.Add(KnownName.Widths, FixTestHelpers.Numbers(seed));
        var font = SimpleFontLoader.Load(dict, false, cancellationToken);
        Span<char> text = stackalloc char[sizeof(uint)];
        const float units = 1000;
        return FuzzInputs.Near(font.GetWidth('!'), seed / units) && font.GetUnicode('!', text) == 1
            && text[0] == (dingbats && symbolic ? '✁' : '!');
    });

    /// <summary>The descriptor's width is independent of whether the declared font subtype agrees with the embedded format.</summary>
    /// <param name="cancellationToken">Cancels font loading.</param>
    [Test]
    public void EmbeddedFormatsKeepDeclaredWidths(CancellationToken cancellationToken) => Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample((trueType, compact, seed) =>
    {
        const float units = 1000;
        using var store = FixTestHelpers.Store();
        var program = compact ? TestFontPrograms.Cff() : TestFontPrograms.Type1(out _);
        var descriptor = new PdfDictionary(store);
        descriptor.Add(KnownName.FontFile3, PdfValue.FromStream(new(new(store), program)));
        var font = new PdfDictionary(store);
        font.Add(KnownName.BaseFont, PdfValue.FromName(store.Names.Intern("Symbol")));
        font.Add(KnownName.FontDescriptor, PdfValue.FromDictionary(descriptor));
        font.Add(KnownName.FirstChar, PdfValue.FromInteger('A'));
        font.Add(KnownName.Widths, FixTestHelpers.Numbers(seed));
        return FuzzInputs.Near(SimpleFontLoader.Load(font, trueType, cancellationToken).GetWidth('A'), seed / units);
    });

    /// <summary>The explicit width array and missing width override program metrics, and AllCap preserves embedded lowercase glyphs.</summary>
    /// <param name="cancellationToken">Cancels font loading.</param>
    [Test]
    public void DescriptorWidthsOverrideFaceMetrics(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.Bool).Sample((seed, embedded) =>
    {
        const float units = 1000;
        using var store = FixTestHelpers.Store();
        var dict = new PdfDictionary(store);
        dict.Add(KnownName.BaseFont, PdfValue.FromName(store.Names.Intern(embedded ? "Test" : "Courier")));
        dict.Add(KnownName.Encoding, PdfValue.FromName(KnownName.WinAnsiEncoding));
        var descriptor = new PdfDictionary(store);
        descriptor.Add(KnownName.Flags, PdfValue.FromInteger((int)(FontFlags.AllCap | FontFlags.Nonsymbolic)));
        descriptor.Add(KnownName.MissingWidth, PdfValue.FromInteger(seed));
        descriptor.Add(KnownName.Ascent, PdfValue.FromInteger(seed + 1));
        descriptor.Add(KnownName.Descent, PdfValue.FromInteger(-seed - 1));
        if (embedded)
        {
            descriptor.Add(KnownName.FontFile2, PdfValue.FromStream(new(new(store), TestFont.Create())));
        }

        dict.Add(KnownName.FontDescriptor, PdfValue.FromDictionary(descriptor));
        dict.Add(KnownName.FirstChar, PdfValue.FromInteger('A'));
        dict.Add(KnownName.Widths, FixTestHelpers.Numbers(seed + 1, seed + sizeof(ushort)));
        foreach (var last in new[] { 0, (int)'A', (int)'Z' })
        {
            dict.Set(KnownName.LastChar, PdfValue.FromInteger(last));
            var font = SimpleFontLoader.Load(dict, embedded, cancellationToken);
            var expectedB = last == 'A' ? seed : seed + sizeof(ushort);
            if (!FuzzInputs.Near(font.Ascent, (seed + 1) / units) || !FuzzInputs.Near(font.Descent, (-seed - 1) / units)
                || !FuzzInputs.Near(font.GetWidth('A'), (seed + 1) / units) || !FuzzInputs.Near(font.GetWidth('B'), expectedB / units)
                || !FuzzInputs.Near(font.GetWidth('a'), (embedded ? seed : seed + 1) / units))
            {
                return false;
            }
        }

        dict.Set(KnownName.FirstChar, PdfValue.FromInteger(-1));
        var invalid = SimpleFontLoader.Load(dict, embedded, cancellationToken);
        dict.Set(KnownName.FirstChar, PdfValue.FromInteger(0));
        dict.Set(KnownName.Widths, PdfValue.FromArray(new(store)));
        return FuzzInputs.Near(invalid.GetWidth('A'), seed / units) && FuzzInputs.Near(SimpleFontLoader.Load(dict, embedded, cancellationToken).GetWidth('A'), seed / units);
    });
}
