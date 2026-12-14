// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks appearance text encoded through a built-in font or a simple font's own Unicode map.</summary>
public sealed class PdfSignatureFontFuzzTests
{
    /// <summary>The first Unicode supplementary scalar.</summary>
    private const int Supplement = 0x10000;

    /// <summary>A one-byte code can represent one supplementary character. A sequence of two letters is not a mapping for its first letter.</summary>
    [Test]
    public void DocumentEncodingUsesCompleteRunesAndItsOwnReplacementCode() =>
        Gen.Select(Gen.Byte, Gen.Byte[1, byte.MaxValue]).Sample(static (offset, size) =>
        {
            var rune = new Rune(Supplement + offset).ToString();
            var utf16 = Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(rune));
            var map = $"begincmap 1 begincodespacerange <00> <FF> endcodespacerange 4 beginbfchar <41> <{utf16}> <3F> <00660069> <21> <003F> <42> <0062> endbfchar endcmap";
            using var store = StoreOpening.Open(TestPdf.Create(1), null);
            var dictionary = AppearanceFontMetrics.CreateFontDictionary(store, AppearanceFont.Helvetica);
            dictionary.Set(KnownName.ToUnicode, PdfValue.FromStream(new(new(store), Encoding.ASCII.GetBytes(map))));
            var id = StoreEditing.Add(store, PdfValue.FromDictionary(dictionary));
            var face = PdfSignatureFont.Open(store, new() { DocumentFont = id });
            var text = $"{rune}猫?";
            byte[] expected = [(byte)'A', (byte)'!', (byte)'!'];
            var codes = face.Encode(text);
            var single = face.Measure(expected, 1);
            return codes.AsSpan().SequenceEqual(expected) && face.Value.AsReference() == id && face.Ascent > 0 && face.Descent >= 0 && single > 0
                && MathF.Abs(face.Measure(codes, size) - (size * single)) < float.Epsilon;
        });

    /// <summary>Built-in appearance fonts use Windows ANSI. Unknown characters produce one question mark per scalar.</summary>
    [Test]
    public void BuiltInUsesOneReplacementPerRune() =>
        Gen.Select(Gen.Enum<AppearanceFont>(), Gen.Byte).Sample(static (font, size) =>
        {
            using var store = StoreOpening.Open(TestPdf.Create(1), null);
            var face = PdfSignatureFont.Open(store, new() { Font = font });
            var codes = face.Encode("A🎉?");
            return codes.AsSpan().SequenceEqual("A??"u8) && face.Value.AsDictionary()!.IsName(KnownName.Type, KnownName.Font)
                && MathF.Abs(face.Measure(codes, size) - AppearanceFontMetrics.MeasureAdvance(font, codes, size)) < float.Epsilon
                && MathF.Abs(face.Ascent - AppearanceFontMetrics.GetAscent(font)) < float.Epsilon && MathF.Abs(face.Descent - AppearanceFontMetrics.GetDescent(font)) < float.Epsilon;
        });
}
