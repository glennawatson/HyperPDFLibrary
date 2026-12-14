// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.TextLayer;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which words are placed and how the writer preserves an existing page when adding them.</summary>
public sealed class PdfTextLayerFuzzTests
{
    /// <summary>The smallest measurable width or height, in points.</summary>
    private const float Minimum = 0.5F;

    /// <summary>Enough fonts to exercise a table larger than the writer's stack storage.</summary>
    private const int ManyFonts = 33;

    /// <summary>Placeable words need both text and finite positive geometry.</summary>
    [Test]
    public void PlacementNeedsTwoFiniteSides() => Gen.Byte.Sample(static origin =>
    {
        var word = new PdfTextLayerWord("A", origin, origin, origin + Minimum, origin + Minimum, 0);
        return PdfTextLayer.IsPlaceable(word) && !PdfTextLayer.IsPlaceable(word with { Text = string.Empty })
            && !PdfTextLayer.IsPlaceable(word with { Right = origin }) && !PdfTextLayer.IsPlaceable(word with { Bottom = origin })
            && !PdfTextLayer.IsPlaceable(word with { Left = float.PositiveInfinity }) && !PdfTextLayer.IsPlaceable(word with { Top = float.NaN });
    });

    /// <summary>Adding successive words preserves prior streams and only installs fonts used by placeable text.</summary>
    /// <param name="initial">The page's original contents and resources.</param>
    [Test]
    [Arguments("")]
    [Arguments("/Contents 4 0 R /Resources << >>")]
    [Arguments("/Contents [4 0 R] /Resources << /Font << /OcrF1 << >> >> >>")]
    public void AppendedWordKeepsTheOriginalContents(string initial)
    {
        var pdf = MiniPdf.Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 400] {initial} >>",
            MiniPdf.Stream(string.Empty, "q Q"));
        Gen.Select(Gen.Int['A', 'Z'], Gen.Bool).Sample((letter, many) =>
        {
            using var document = PdfDocumentReader.Open(pdf, null);
            var store = document.Objects;
            var page = PdfDocumentPages.GetPage(document, 0);
            var font = new PdfStandardTextLayerFont(store, AppearanceFont.Helvetica);
            var fonts = new IPdfTextLayerFont[many ? ManyFonts : 1];
            Array.Fill(fonts, font);
            var text = ((char)letter).ToString();
            var word = new PdfTextLayerWord(text, 0, 0, letter, letter, fonts.Length - 1);
            PdfTextLayerWord[] words = [default, word with { Font = -1 }, word];
            if (PdfTextLayer.Append(store, page, words, fonts) != 1 || PdfTextLayer.Append(store, page, words, fonts) != 1)
            {
                return false;
            }

            var contents = PdfPageAnnotations.GetPageDictionary(store, page).GetArray(KnownName.Contents)!;
            using var budget = FuzzInputs.Budget();
            var last = contents.Get(contents.Count - 1).AsStream()!.DecodeToArray(budget.Token);
            return Encoding.ASCII.GetString(last).Contains($"({text}) Tj", StringComparison.Ordinal)
                && PdfStandardTextLayerFont.Covers(text) && !PdfStandardTextLayerFont.Covers("😀");
        });
    }

    /// <summary>Empty input, unusable metrics and invalid page identities do not install a content stream.</summary>
    [Test]
    public void WordsWithoutUsableFontMetricsDoNotChangeThePage()
    {
        var pdf = MiniPdf.Build("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>", "<< /Type /Page /Parent 2 0 R >>");
        Gen.Int['A', 'Z'].Sample(letter =>
        {
            using var document = PdfDocumentReader.Open(pdf, null);
            var store = document.Objects;
            var page = PdfDocumentPages.GetPage(document, 0);
            var word = new PdfTextLayerWord(((char)letter).ToString(), 0, 0, letter, letter, 0);
            var noSpan = new PdfCodedTextLayerFont(default, new() { [letter] = 0 }, [1], 0, 0);
            var noInk = new PdfCodedTextLayerFont(default, new() { [letter] = 0 }, [0], 1, 0);
            var noCode = new PdfCodedTextLayerFont(default, [], [], 1, 0);
            var direct = new PdfPage(0, default, page.Dictionary, default);
            return PdfTextLayer.Append(store, direct, [word], [noInk]) == 0
                && PdfTextLayer.Append(store, page, [], [noInk]) == 0 && PdfTextLayer.Append(store, page, [word], []) == 0
                && PdfTextLayer.Append(store, page, [word], [noSpan]) == 0 && PdfTextLayer.Append(store, page, [word], [noInk]) == 0
                && PdfTextLayer.Append(store, page, [word], [noCode]) == 0
                && !PdfPageAnnotations.GetPageDictionary(store, page).ContainsKey(KnownName.Contents);
        });
    }
}
