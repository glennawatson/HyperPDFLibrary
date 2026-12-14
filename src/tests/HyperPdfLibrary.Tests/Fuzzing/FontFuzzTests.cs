// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.CMaps;
using HyperPdfLibrary.Fonts.Generation;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Random and damaged font programs and CMaps: they parse or are refused, and every glyph of what parses reads without throwing.</summary>
public sealed class FontFuzzTests
{
    /// <summary>The weight of damaged real data against random bytes.</summary>
    private const int DamagedWeight = 3;

    /// <summary>The weight of token soup against random bytes in the CMap fuzz.</summary>
    private const int SoupWeight = 3;

    /// <summary>The most glyphs read from one parsed program.</summary>
    private const int MaximumGlyphs = 64;

    /// <summary>The most character codes looked up in one parsed program or CMap.</summary>
    private const int MaximumCodes = 256;

    /// <summary>The most tokens in a generated CMap.</summary>
    private const int MaximumCMapTokens = 200;

    /// <summary>The longest generated font name.</summary>
    private const int MaximumFontName = 64;

    /// <summary>The CMap words and pieces generated CMaps are made of.</summary>
    private static readonly string[] CMapTokens =
    [
        "begincodespacerange", "endcodespacerange", "beginbfchar", "endbfchar", "beginbfrange", "endbfrange",
        "begincidchar", "endcidchar", "begincidrange", "endcidrange", "beginnotdefrange", "endnotdefrange", "usecmap",
        "/CIDInit", "/ProcSet", "findresource", "begin", "end", "def", "dict", "begincmap", "endcmap", "CMapName", "/WMode",
        "<00>", "<FF>", "<0000>", "<FFFF>", "<20>", "<7E>", "<0041>", "<D83DDE00>", "<00410042>", "<>", "<0>", "<123>",
        "[", "]", "<<", ">>", "0", "1", "3", "100", "65535", "-1", "2147483647", "(", ")", "/Identity-H", "%",
    ];

    /// <summary>The descriptor keys a program is embedded under, with the program stream's /Subtype where one is needed.</summary>
    private static readonly (KnownName Key, KnownName Subtype)[] FontFileKeys =
    [
        (KnownName.FontFile, KnownName.None),
        (KnownName.FontFile2, KnownName.None),
        (KnownName.FontFile3, KnownName.Type1C),
        (KnownName.FontFile3, KnownName.OpenType),
    ];

    /// <summary>Gets damaged copies of a TrueType and a CFF program.</summary>
    private static Gen<byte[]> DamagedPrograms { get; } = Gen.OneOf(FuzzInputs.Damaged(TestFont.Create()), FuzzInputs.Damaged(TestCffFont.Create()));

    /// <summary>Gets CMap text made of CMap words, hex strings and numbers.</summary>
    private static Gen<byte[]> CMapSoup { get; } =
        Gen.OneOf(CMapTokens).Array[0, MaximumCMapTokens].Select(static tokens => Encoding.ASCII.GetBytes(string.Join('\n', tokens)));

    /// <summary>
    /// Random bytes and damaged TrueType and CFF programs, embedded under any descriptor key, load as a program or as none, and
    /// every glyph and code of a program that loads reads or is refused with a <see cref="PdfException"/>.
    /// </summary>
    [Test]
    public void EmbeddedProgramsLoadOrAreRefused() =>
        Gen.Select(Gen.Frequency((1, FuzzInputs.Bytes), (DamagedWeight, DamagedPrograms)), Gen.OneOf(FontFileKeys), Gen.Int[0, FuzzInputs.MaximumBytes]).Sample(static (data, file, length1) =>
        {
            var stream = new PdfDictionary(null);
            stream.Add(KnownName.Length1, PdfValue.FromInteger(length1));
            if (file.Subtype != KnownName.None)
            {
                stream.Add(KnownName.Subtype, PdfValue.FromName(file.Subtype));
            }

            var descriptor = new PdfDictionary(null);
            descriptor.Add(KnownName.Type, PdfValue.FromName(KnownName.FontDescriptor));
            descriptor.Add(file.Key, PdfValue.FromStream(new(stream, data)));
            if (EmbeddedFontLoader.Load(FontDescriptor.Read(descriptor)) is not { } font)
            {
                return;
            }

            _ = font.FontMatrix;
            _ = font.BoundingBox;
            _ = font.Ascent;
            _ = font.Descent;

            // Glyph data is read when a glyph is drawn, so a damaged glyph is refused then, one glyph at a time.
            for (var glyph = 0; glyph < Math.Min(font.GlyphCount, MaximumGlyphs); glyph++)
            {
                var index = glyph;
                FuzzInputs.RunAllowingRejection(() =>
                {
                    var recorder = new OutlineRecorder();
                    font.DecodeGlyph(index, ref recorder);
                });

                // A CFF advance comes from running the glyph's charstring, so it is refused the same way.
                FuzzInputs.RunAllowingRejection(() => _ = font.GetAdvanceWidth(index));
                _ = font.GetGlyphName(glyph);
            }

            for (var code = 0; code < MaximumCodes; code++)
            {
                _ = font.GetGlyphByCharCode(code);
                _ = font.GetGlyphByUnicode(code);
            }
        });

    /// <summary>
    /// Random bytes and damaged CFF data parse as a CFF program, are not one, or are refused with a <see cref="PdfException"/>
    /// when they start like a program but are damaged.
    /// </summary>
    [Test]
    public void CffProgramsParseOrAreRefused() =>
        Gen.Frequency((1, FuzzInputs.Bytes), (DamagedWeight, FuzzInputs.Damaged(TestCffFont.Create()))).Sample(static data =>
            FuzzInputs.RunAllowingRejection(() => _ = CffProgram.TryParse(data, out _)));

    /// <summary>Random bytes and damaged TrueType data give a table directory or none.</summary>
    [Test]
    public void SfntDirectoriesReadOrAreRefused() =>
        Gen.Frequency((1, FuzzInputs.Bytes), (DamagedWeight, FuzzInputs.Damaged(TestFont.Create()))).Sample(static data =>
        {
            _ = SfntDirectory.TryRead(data, out _);
        });

    /// <summary>Random bytes and CMap soup parse as an embedded CMap, and every one- and two-byte code looks up without throwing.</summary>
    [Test]
    public void EmbeddedCMapsParse() =>
        Gen.Frequency((1, FuzzInputs.Bytes), (SoupWeight, CMapSoup)).Sample(static data => FuzzInputs.RunAllowingRejection(() => _ = CMap.Parse(data)));

    /// <summary>Random bytes and CMap soup parse as a ToUnicode map, and every code maps without throwing.</summary>
    [Test]
    public void ToUnicodeMapsParse() =>
        Gen.Frequency((1, FuzzInputs.Bytes), (SoupWeight, CMapSoup)).Sample(static data => FuzzInputs.RunAllowingRejection(() => _ = ToUnicodeMap.Parse(data)));

    /// <summary>Random bytes parse as a packed binary CMap or are refused with a <see cref="PdfException"/>.</summary>
    [Test]
    public void BinaryCMapsParseOrAreRefused() =>
        FuzzInputs.Bytes.Sample(static data => FuzzInputs.RunAllowingRejection(() => _ = BinaryCMapReader.Parse(data, CancellationToken.None)));

    /// <summary>Any text parses as a font name without throwing.</summary>
    [Test]
    public void FontNamesParse() =>
        Gen.Frequency((1, Gen.String), (1, Gen.Char["ABCDEFabcdef+-,_ BoldItalicMTPS"].Array[0, MaximumFontName].Select(static letters => new string(letters))))
            .Sample(static name => _ = ParsedFontName.Parse(name));

    /// <summary>Random bytes and token soup parse as a form field's default appearance without throwing.</summary>
    [Test]
    public void DefaultAppearancesParse() => FuzzInputs.BytesOrSyntax.Sample(static data => _ = DefaultAppearance.Parse(data));
}
