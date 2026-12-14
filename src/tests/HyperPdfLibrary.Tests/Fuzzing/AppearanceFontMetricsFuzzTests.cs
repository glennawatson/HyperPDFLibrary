// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks base font metrics and annotation text encoding.</summary>
public sealed class AppearanceFontMetricsFuzzTests
{
    /// <summary>The regular, bold, italic and bold italic faces in each family.</summary>
    private const int Faces = 4;

    /// <summary>The families covered by the built-in appearance metrics.</summary>
    private const int Families = 3;

    /// <summary>The bit selecting the slanted face.</summary>
    private const int Italic = 2;

    /// <summary>The error allowed when adding advances.</summary>
    private const float Tolerance = 0.0001F;

    /// <summary>The number of generated text runs.</summary>
    private const int Samples = 48;

    /// <summary>All twelve face names are distinct; selecting the same family again for an invalid index falls back to Helvetica.</summary>
    [Test]
    public void EveryStandardFaceHasADistinctDictionaryName() =>
        Gen.Byte.Sample(
            static offset =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var faces = Enum.GetValues<AppearanceFont>();
                var names = new HashSet<PdfName>();
                for (var i = 0; i < faces.Length; i++)
                {
                    var font = faces[(offset + i) % faces.Length];
                    var dictionary = AppearanceFontMetrics.CreateFontDictionary(document.Objects, font);
                    _ = names.Add(dictionary.GetName(KnownName.BaseFont));
                }

                return names.Count == Faces * Families && AppearanceFontMetrics.GetBaseFontName((AppearanceFont)(-1)).SequenceEqual("Helvetica"u8);
            },
            iter: Samples);

    /// <summary>The standard font dictionary agrees with the selected face. A text run's ink is the union of each glyph at its pen position.</summary>
    [Test]
    public void FontSelectionAndRunMetricsAgree() =>
        Gen.Select(Gen.Int[-1, Families], Gen.Bool, Gen.Bool, Gen.Byte.Array[0, Faces], Gen.Byte).Sample(
            static (family, bold, italic, codes, size) =>
            {
                using var document = StructureDocuments.Open(string.Empty);
                var font = AppearanceFontMetrics.FromStyle(family, bold, italic);
                var expected = ((family is >= 0 and < Families ? family : 0) * Faces) + (bold ? 1 : 0) + (italic ? Italic : 0);
                var store = document.Objects;
                var fontDictionary = AppearanceFontMetrics.CreateFontDictionary(store, font);
                var name = store.Names.GetSpelling(fontDictionary.GetName(KnownName.BaseFont));
                if (expected != (int)font || !name.SequenceEqual(AppearanceFontMetrics.GetBaseFontName(font)))
                {
                    return false;
                }

                var selected = family < 0 ? (AppearanceFont)(-1) : font;
                var pen = 0F;
                var bounds = default(PdfRectangle);
                for (var i = 0; i < codes.Length; i++)
                {
                    var box = AppearanceFontMetrics.GetGlyphBox(selected, codes[i]);
                    PdfRectangle positioned = new(pen + (box.Left * size), box.Bottom * size, pen + (box.Right * size), box.Top * size);
                    bounds = i == 0 ? positioned : bounds.Union(positioned);
                    pen += AppearanceFontMetrics.GetAdvance(selected, codes[i]) * size;
                }

                return bounds == AppearanceFontMetrics.MeasureInk(selected, codes, size)
                    && Math.Abs(pen - AppearanceFontMetrics.MeasureAdvance(selected, codes, size)) <= Tolerance
                    && AppearanceFontMetrics.GetAscent(selected) > 0 && AppearanceFontMetrics.GetDescent(selected) < 0;
            },
            iter: Samples);

    /// <summary>Encoding skips non-WinAnsi scalars and never writes past the supplied buffer.</summary>
    [Test]
    public void WinAnsiEncodingWritesOnlyRepresentableScalars() =>
        Gen.Select(Gen.Int[0, Faces], Gen.OneOf(0x20, 0xFF, 0x7E, 0xA0)).Sample(static (capacity, latin) =>
        {
            Span<byte> buffer = stackalloc byte[Faces];
            buffer.Fill(byte.MaxValue);
            var actual = AppearanceFontMetrics.Encode($"{(char)latin}🙂€X", buffer[..capacity]);
            ReadOnlySpan<byte> expected = [(byte)latin, 0x80, (byte)'X'];
            return actual == Math.Min(capacity, expected.Length) && buffer[..actual].SequenceEqual(expected[..actual])
                && !AppearanceFontMetrics.TryEncode(0, out _) && !AppearanceFontMetrics.TryEncode(0x120AC, out _) && !AppearanceFontMetrics.TryEncode(-0x10000, out _);
        });
}
