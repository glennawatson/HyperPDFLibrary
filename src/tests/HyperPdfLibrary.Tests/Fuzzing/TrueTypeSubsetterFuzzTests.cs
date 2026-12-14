// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Compat;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks TrueType subsetting over damaged fonts.</summary>
public sealed class TrueTypeSubsetterFuzzTests
{
    /// <summary>The number of generated fonts.</summary>
    private const int Samples = 3000;

    /// <summary>The most bytes changed in a font.</summary>
    private const int MostChanges = 6;

    /// <summary>The number of leading bytes holding the header and table directory.</summary>
    private const int Directory = 300;

    /// <summary>The zero bytes appended after the font, which a subset drops.</summary>
    private const int Padding = 4096;

    /// <summary>The number of glyphs that can be asked for.</summary>
    private const int Glyphs = 120;

    /// <summary>A subset is only returned when it is smaller than the stored program.</summary>
    [Test]
    public void SubsetsAreSmaller()
    {
        var font = TestFont.Create();
        var change = Gen.Select(Gen.OneOf(Gen.Int[0, Directory], Gen.Int[0, font.Length - 1]), Gen.Byte);
        Gen.Select(change.Array[0, MostChanges], Gen.Int[0, font.Length], Gen.Int[0, Glyphs].Array, Gen.Bool, Gen.Bool).Sample(
            (changes, length, wanted, truncated, padded) =>
            {
                var damaged = font[..(truncated ? length : font.Length)];
                foreach (var (at, value) in changes)
                {
                    if (at < damaged.Length)
                    {
                        damaged[at] = value;
                    }
                }

                return IsSmaller(padded ? [.. damaged, .. new byte[Padding]] : damaged, wanted, padded);
            },
            iter: Samples);
    }

    /// <summary>Keeping every glyph is no smaller, but the character map can still be replaced.</summary>
    [Test]
    public void NothingIsGainedByKeepingEveryGlyph() =>
        Gen.Select(Gen.Int[0, Glyphs], Gen.Byte.Array[0, MostChanges]).Sample(
            static (extra, cmap) =>
            {
                var font = TestFont.Create();
                using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
                using var glyphs = new CodeBitSet(true);
                for (var glyph = 0; glyph <= Glyphs + extra; glyph++)
                {
                    _ = glyphs.Add(glyph);
                }

                var program = new PdfStream(new(document.Objects), font);

                return TrueTypeSubsetter.Subset(program, glyphs, document.Objects.ScratchPools, CancellationToken.None) is null
                    && TrueTypeSubsetter.SubsetWithCmap(font, glyphs, cmap, CancellationToken.None) is not null
                    && TrueTypeSubsetter.SubsetWithCmap([], glyphs, cmap, CancellationToken.None) is null;
            },
            iter: Glyphs);

    /// <summary>A subset that compresses no smaller than the program as it stands is not used.</summary>
    [Test]
    public void SubsetsThatCompressNoBetterAreDropped() =>
        Gen.Select(Gen.Int[0, Glyphs], Gen.Int[1, MostChanges]).Sample(
            static (extra, padding) =>
            {
                using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
                using var glyphs = new CodeBitSet(true);
                for (var glyph = 0; glyph <= Glyphs + extra; glyph++)
                {
                    _ = glyphs.Add(glyph);
                }

                var stored = default(PooledBuffer);
                byte[] padded = [.. TestFont.Create(), .. new byte[padding]];
                ZLibCodec.Compress(padded, PdfCompressionLevel.Smallest, ref stored, document.Objects.ScratchPools);
                var dictionary = new PdfDictionary(document.Objects);
                dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.FlateDecode));
                var program = new PdfStream(dictionary, stored.ToArray());
                stored.Dispose();

                return TrueTypeSubsetter.Subset(program, glyphs, document.Objects.ScratchPools, CancellationToken.None) is null;
            },
            iter: Glyphs);

    /// <summary>Subsets one program.</summary>
    /// <param name="font">The font.</param>
    /// <param name="wanted">The glyphs to keep, or every glyph when the program is padded.</param>
    /// <param name="padded">Whether the program carries padding and is stored compressed.</param>
    /// <returns><see langword="true"/> when the result is acceptable.</returns>
    private static bool IsSmaller(byte[] font, int[] wanted, bool padded)
    {
        using var document = PdfDocumentReader.Open(TestPdf.Create(1), null);
        var store = document.Objects;
        var dictionary = new PdfDictionary(store);
        var stored = default(PooledBuffer);
        using var glyphs = new CodeBitSet(true);
        try
        {
            if (padded)
            {
                dictionary.Set(KnownName.Filter, PdfValue.FromName(KnownName.FlateDecode));
                StreamRecompressor.Deflate(font, ref stored);
                for (var glyph = 0; glyph <= Glyphs; glyph++)
                {
                    _ = glyphs.Add(glyph);
                }
            }
            else
            {
                stored.Write(font);
                foreach (var glyph in wanted)
                {
                    _ = glyphs.Add(glyph);
                }
            }

            var program = new PdfStream(dictionary, stored.ToArray());
            var subset = TrueTypeSubsetter.Subset(program, glyphs, store.ScratchPools, CancellationToken.None);
            return subset is null || subset.RawLength < program.RawLength;
        }
        finally
        {
            stored.Dispose();
        }
    }
}
