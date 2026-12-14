// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Rendering;
using HyperPdfLibrary.TextLayer;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks OCR tile sizing and word placement using a one-pixel scan drawn at different sizes.</summary>
public sealed class PdfOcrOrchestratorFuzzTests
{
    /// <summary>The largest side of the scan in page points.</summary>
    private const int LargestSide = 64;

    /// <summary>The samples per rendering property.</summary>
    private const int RenderingSamples = 32;

    /// <summary>The bytes in a rendered BGRA pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>A geometry-only region has integer sides but need not fit a BGRA byte array.</summary>
    /// <returns>The property run.</returns>
    [Test]
    public Task GeometryOnlyRegionsAreNotLimitedByPixelStorage() =>
        Gen.Select(Gen.Int[1, LargestSide], Gen.Bool).SampleAsync(
            static async (shortSide, wide) =>
            {
                using var document = PdfDocumentReader.Open(Scan(wide ? LargestSide : shortSide, wide ? shortSide : LargestSide), null);
                var options = new PdfOcrOptions { MaximumPixels = long.MaxValue, Scale = int.MaxValue, SmallestSide = 1 };
                PdfOcrRegion? seen = null;
                using var budget = FuzzInputs.Budget();
                _ = await PdfOcrOrchestrator.RecogniseAsync(
                    document,
                    (region, _) =>
                    {
                        seen = region;
                        return ValueTask.FromResult<IReadOnlyList<PdfOcrWord>?>(null);
                    },
                    options,
                    budget.Token);
                return seen is not null && seen.Pixels.IsEmpty && seen.PixelWidth > 0 && seen.PixelHeight > 0
                    && (long)seen.PixelWidth * seen.PixelHeight > Array.MaxLength / PixelBytes
                    && (double)MathF.Ceiling(LargestSide * MathF.BitIncrement(seen.Scale)) > int.MaxValue;
            },
            iter: RenderingSamples);

    /// <summary>Clipped boxes containing a glyph centre are skipped; thin boxes and boxes outside the page are ignored.</summary>
    [Test]
    public void RegionsAreClippedBeforeCountingText() => Gen.Int[1, LargestSide].Sample(static offset =>
    {
        var inside = new PdfViewerRect(offset, offset, offset + 1, offset + 1);
        PdfMarkedImage[] images =
        [
            new(new(-offset, -offset, offset, offset), -1, false),
            new(inside, -1, false),
            new(inside with { Right = offset }, -1, false),
            new(inside with { Bottom = offset }, -1, false),
        ];
        PdfMarkedGlyph[] glyphs =
        [
            new(inside, -1, false, 0, 1, 1),
            new(new(-1, 0, -1, 0), -1, false, 0, 1, 1),
            new(new(0, -1, 0, -1), -1, false, 0, 1, 1),
            new(new(0, offset + 1, 0, offset + 1), -1, false, 0, 1, 1),
        ];
        var content = new PdfMarkedContentPage(0, "A", glyphs, McidGraphics.Empty, true, new(images, [], offset + 1, offset + 1), default);
        var regions = new List<PdfViewerRect>();
        var withText = new List<PdfViewerRect>();
        PdfOcrOrchestrator.FindRegions(content, new() { SmallestSide = 1, ExistingGlyphLimit = 0 }, regions, withText);
        return regions.SequenceEqual([new PdfViewerRect(0, 0, offset, offset)]) && withText.SequenceEqual([inside]);
    });

    /// <summary>Pages without regions are skipped. A failed tile draw still supplies geometry on the following page.</summary>
    /// <returns>The property run.</returns>
    [Test]
    public Task MissingRendererPageKeepsTheScanGeometry() =>
        Gen.Int[1, LargestSide].SampleAsync(
            static async side =>
            {
                var pdf = MiniPdf.Build(
                    "<< /Type /Catalog /Pages 2 0 R >>",
                    "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 100 100] >>",
                    "<< /Type /Page /Parent 2 0 R >>",
                    "<< /Type /Page /Parent 2 0 R /Contents 5 0 R /Resources << /XObject << /Im 6 0 R >> >> >>",
                    MiniPdf.Stream(string.Empty, string.Create(CultureInfo.InvariantCulture, $"q {side} 0 0 {side} 0 0 cm /Im Do Q")),
                    MiniPdf.Stream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", "A"));
                using var document = PdfDocumentReader.Open(pdf, null);
                using var renderer = new RenderTestPage(Scan(1, 1));
                using var budget = FuzzInputs.Budget();
                var options = new PdfOcrOptions { Renderer = renderer.Renderer, SmallestSide = 1 };
                var seen = false;
                var reports = await PdfOcrOrchestrator.RecogniseAsync(
                    document,
                    (region, _) =>
                    {
                        seen = region.PageIndex == 1 && region.Pixels.IsEmpty;
                        return ValueTask.FromResult<IReadOnlyList<PdfOcrWord>?>(null);
                    },
                    options,
                    budget.Token);
                var skipped = await PdfOcrOrchestrator.RecogniseAsync(document, static (_, _) => throw new InvalidOperationException(), options with { ExistingGlyphLimit = -1 }, budget.Token);
                return seen && reports.Single().PageIndex == 1 && skipped.Single().RegionsWithText.Count == 1;
            },
            iter: RenderingSamples);

    /// <summary>Rounding the sides to pixels must not exceed the requested pixel budget.</summary>
    /// <returns>The property run.</returns>
    [Test]
    public Task RoundedTileStaysWithinBudget() =>
        Gen.Select(Gen.Int[1, LargestSide], Gen.Int[1, LargestSide], Gen.Int[1, LargestSide], Gen.Bool).SampleAsync(
            static async (width, height, limit, draw) =>
            {
                using var page = new RenderTestPage(Scan(width, height));
                var options = new PdfOcrOptions { MaximumPixels = limit, SmallestSide = 1, Renderer = draw ? page.Renderer : null };
                PdfOcrRegion? region = null;
                using var budget = FuzzInputs.Budget();
                var reports = await PdfOcrOrchestrator.RecogniseAsync(
                    page.Document,
                    (input, _) =>
                    {
                        region = input;
                        return ValueTask.FromResult<IReadOnlyList<PdfOcrWord>?>(null);
                    },
                    options,
                    budget.Token);
                if (region is null)
                {
                    return false;
                }

                var pixels = (long)region.PixelWidth * region.PixelHeight;
                return pixels <= limit && region.PixelWidth > 0 && region.PixelHeight > 0
                    && region.PixelWidth == Math.Max(1, (int)MathF.Ceiling(width * region.Scale))
                    && region.PixelHeight == Math.Max(1, (int)MathF.Ceiling(height * region.Scale))
                    && region.Pixels.Length == (draw ? pixels * PixelBytes : 0)
                    && reports.Single().WordsWritten == 0;
            },
            iter: RenderingSamples);

    /// <summary>Confident words are kept, faint words reported and blank words ignored.</summary>
    /// <returns>The property run.</returns>
    [Test]
    public Task WordConfidenceAndWriteOptionDetermineTheReport() =>
        Gen.Select(Gen.Int['A', 'Z'], Gen.Bool, Gen.Bool).SampleAsync(
            static async (letter, write, defaults) =>
            {
                using var document = PdfDocumentReader.Open(Scan(LargestSide, LargestSide), null);
                var text = ((char)letter).ToString();
                var options = defaults ? null : PdfOcrOptions.Default with { WriteTextLayer = write };
                using var budget = FuzzInputs.Budget();
                var reports = await PdfOcrOrchestrator.RecogniseAsync(
                    document,
                    (region, _) =>
                    {
                        var bounds = new PdfViewerRect(0, 0, region.Scale, region.Scale);
                        return ValueTask.FromResult<IReadOnlyList<PdfOcrWord>?>([new(text, bounds, 1), new(text, bounds, 0), new(" ", bounds, 1)]);
                    },
                    options,
                    budget.Token);
                var report = reports.Single();
                return report.PageIndex == 0 && report.Regions.Count == 1 && report.RegionsWithText.Count == 0
                    && report.Words.Single().Text == text && report.DuplicateWords.Count == 0 && report.LowConfidenceWords.Single().Text == text
                    && report.WordsWritten == (defaults || write ? 1 : 0);
            },
            iter: RenderingSamples);

    /// <summary>Builds a PDF containing a single grey image scaled to the full page.</summary>
    /// <param name="width">The page width.</param>
    /// <param name="height">The page height.</param>
    /// <returns>The PDF bytes.</returns>
    private static byte[] Scan(int width, int height)
    {
        var pdf = new RenderTestPdf(width, height) { Content = string.Create(CultureInfo.InvariantCulture, $"q {width} 0 0 {height} 0 0 cm /Im Do Q") };
        var image = pdf.AddStream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", [0x80]);
        pdf.Resources = string.Create(CultureInfo.InvariantCulture, $"/XObject << /Im {image} 0 R >>");
        return pdf.ToBytes();
    }
}
