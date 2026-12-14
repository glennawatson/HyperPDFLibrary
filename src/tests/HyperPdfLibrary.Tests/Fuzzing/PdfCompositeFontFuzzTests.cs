// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.CMaps;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Fonts;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks character decoding, width, Unicode and outline lookup on embedded composite fonts.</summary>
public sealed class PdfCompositeFontFuzzTests
{
    /// <summary>A missing substitute glyph asks the document's font provider for that character, not its CID.</summary>
    [Test]
    public void FallbackMustContainTheCharacter() => Gen.Byte.Sample(static seed =>
    {
        var code = 1 + seed;
        foreach (var hasFace in new[] { false, true })
        {
            foreach (var hasGlyph in new[] { false, true })
            {
                var provider = new SystemFontMatcherFuzzTests.Provider { Character = hasFace ? new("Fallback") { MissingCharacter = hasGlyph ? -1 : code } : null };
                var services = new PdfDrawingServices(new() { Fonts = provider });
                using var store = StoreOpening.OpenWith(TestPdf.Create(1), services.PasswordlessOpenOptions);
                using var face = new SubstituteFace(new SystemFontMatcherFuzzTests.Face("Primary") { MissingCharacter = code }, false);
                var cmap = new CompositeCMap(CMap.IdentityH, CidCoding.Utf32, CjkScript.None);
                var data = new CompositeFontData(cmap, face, CidGlyphRoute.Identity, CidMetricsTable.Empty, 1, CidMetricsTable.Empty, default, null, null, default);
                var font = new PdfCompositeFont(new(store), data, services.FontResources);
                var outline = font.GetOutline(code);
                if ((outline is not null) != (hasFace && hasGlyph) || !ReferenceEquals(outline, font.GetOutline(code)))
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>A substitute tries the collection before the explicit text map when drawing; extraction gives priority to the explicit map.</summary>
    [Test]
    public void CollectionAndTextHaveDifferentPriorities() => Gen.Byte.Sample(static seed =>
    {
        var scalar = (char)(1 + (seed % byte.MaxValue));
        using var face = new SubstituteFace(new SystemFontMatcherFuzzTests.Face("Selected"), false);
        var mapping = new CompositeCMap(CMap.IdentityH, CidCoding.Cid, CjkScript.Japanese);
        var unicode = ToUnicodeMap.Parse("beginbfchar <01> <0042> <02> <0043> endbfchar"u8);
        var table = new CidToUnicodeTable(['\0', scalar], []);
        var data = new CompositeFontData(mapping, face, CidGlyphRoute.Identity, CidMetricsTable.Empty, 0, CidMetricsTable.Empty, default, unicode, table, default);
        var font = new PdfCompositeFont(new(null), data, new());
        Span<char> output = stackalloc char[1];
        return font.GetOutline(1) is { } first && FuzzInputs.Near(first.Bounds.Width, scalar)
            && font.GetOutline(sizeof(ushort)) is { } second && FuzzInputs.Near(second.Bounds.Width, 'C')
            && font.GetUnicode(1, output) == 1 && output[0] == 'B' && font.GetOutline(0) is null;
    });

    /// <summary>System outlines are cached independently for byte codes and supplementary scalars, including absent glyphs.</summary>
    [Test]
    public void SubstituteOutlinesFollowUnicode() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, vertical) =>
    {
        var resources = new PdfFontResources();
        using var face = new SubstituteFace(new SystemFontMatcherFuzzTests.Face("Substitute"), false);
        var mapping = new CompositeCMap(vertical ? CMap.IdentityV : CMap.IdentityH, CidCoding.Utf32, CjkScript.None);
        var data = new CompositeFontData(mapping, face, CidGlyphRoute.Identity, CidMetricsTable.Empty, 1, CidMetricsTable.Empty, default, null, null, default);
        var font = new PdfCompositeFont(new(null), data, resources);
        var narrow = 1 + (seed % byte.MaxValue);
        var wide = 0x10000 + seed;
        var first = font.GetOutline(narrow);
        var second = font.GetOutline(wide);
        Span<char> pair = stackalloc char[sizeof(ushort)];
        if (font.GetUnicode(wide, pair) != pair.Length || char.ConvertToUtf32(pair[0], pair[1]) != wide || font.GetUnicode(wide, pair[..1]) != 0)
        {
            return false;
        }

        return first is { IsEmpty: false } && second is { IsEmpty: false } && ReferenceEquals(first, font.GetOutline(narrow))
            && ReferenceEquals(second, font.GetOutline(wide)) && FuzzInputs.Near(first.Bounds.Width, narrow) && FuzzInputs.Near(second.Bounds.Width, 1)
            && font.GetOutline(-1) is null && font.GetOutline(0) is null && font.GetOutline(-1) is null;
    });

    /// <summary>A CIDFontType0 and a CIDFontType2 honour the same metrics and Unicode maps without sharing their glyph numbering.</summary>
    [Test]
    public void MetricsFollowTheCidRatherThanTheGlyph() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (width, cff, vertical, mapped) =>
    {
        const int cid = TestFontPrograms.CidA;
        const int units = 1000;
        const string unicode = "beginbfrange <0022> <0023> <0041> endbfrange";
        var route = new byte[(cid + 1) * sizeof(ushort)];
        route[^1] = TestFontPrograms.CidB;
        var entries = string.Create(CultureInfo.InvariantCulture, $"/DW {units} /W [{cid} [{width}]] /DW2 [{width} -{units}] /W2 [{cid} [-{width} 1 {width}]]");
        using var doc = new FontTestDocument(new()
        {
            Subtype = "Type0", CidSubtype = cff ? "CIDFontType0" : "CIDFontType2", CidEncoding = vertical ? "/Identity-V" : "/Identity-H",
            CidEntries = entries, CidToGidMap = !cff && mapped ? route : null, Program = cff ? TestFontPrograms.CidCff() : TestFont.Create(),
            FileKey = cff ? "FontFile3" : "FontFile2", FileEntries = cff ? "/Subtype /CIDFontType0C" : string.Empty, Flags = sizeof(uint), ToUnicode = mapped ? unicode : null,
        });
        var font = (PdfCompositeFont)doc.Font;
        var text = new char[PdfFont.MaxUnicodeLength];
        var length = font.GetUnicode(cid, text);
        font.GetVerticalMetrics(cid, out var advance, out var x, out var y);
        if (font.IsVertical != vertical || font.IsType3 || font.IsBold || font.Ascent < 0 || font.Descent > 0 || font.Source.IsSubstitute
            || font.ReadCode([0, cid], out var code) != sizeof(ushort) || code != cid || !FuzzInputs.Near(font.GetWidth(cid), width / (float)units)
            || !FuzzInputs.Near(advance, vertical ? -width / (float)units : -1) || !FuzzInputs.Near(x, vertical ? 1F / units : width / (float)(units * sizeof(ushort)))
            || !FuzzInputs.Near(y, width / (float)units) || font.IsWordSpace(' ', sizeof(ushort)) || length != (mapped ? 1 : 0)
            || (mapped && text[0] != 'A') || font.GetUnicode(cid, []) != 0)
        {
            return false;
        }

        var outline = font.GetOutline(cid);
        font.GetVerticalMetrics(cid + 1, out advance, out x, out y);
        return outline is { IsEmpty: false } && ReferenceEquals(outline, font.GetOutline(cid))
            && FuzzInputs.Near(font.GetWidth(cid + 1), 1) && FuzzInputs.Near(advance, -1) && FuzzInputs.Near(x, 1F / sizeof(ushort))
            && FuzzInputs.Near(y, width / (float)units) && (cff || !mapped || (font.GetGlyph(cid + 1) == -1 && font.GetOutline(cid + 1) is null));
    });

    /// <summary>The loader requires exactly one descendant dictionary and a usable encoding.</summary>
    /// <param name="cancellationToken">Cancels font loading.</param>
    [Test]
    public void DamagedDescendantsDoNotLoad(CancellationToken cancellationToken) => Gen.Byte.Sample(seed =>
    {
        var font = new PdfDictionary(null);
        var child = PdfValue.FromDictionary(new(null));
        PdfValue[] invalid = [PdfValue.FromInteger(seed), FixTestHelpers.Array(), FixTestHelpers.Array(child, child), FixTestHelpers.Array(PdfValue.FromInteger(seed)), FixTestHelpers.Array(child)];
        foreach (var descendants in invalid)
        {
            font.Set(KnownName.DescendantFonts, descendants);
            if (CompositeFontLoader.Load(font, cancellationToken) is not null)
            {
                return false;
            }
        }

        return true;
    });
}
