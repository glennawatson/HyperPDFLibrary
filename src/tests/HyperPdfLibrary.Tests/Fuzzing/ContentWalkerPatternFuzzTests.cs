// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that operations which walk a page without drawing it pass over tiling patterns under a drawing backend.</summary>
public sealed class ContentWalkerPatternFuzzTests
{
    /// <summary>The largest random tile step.</summary>
    private const int LargestStep = 20;

    /// <summary>The paint type of a pattern coloured by its user.</summary>
    private const int Uncoloured = 2;

    /// <summary>A page filled with a tiling pattern lists its colorants and marked content; the pattern's cell is recorded by no one.</summary>
    [Test]
    public void TilingPatternsDoNotStopAWalk() =>
        Gen.Select(Gen.Int[1, LargestStep], Gen.Bool).Sample(static (step, coloured) =>
        {
            const string page = "/P cs 0.5 scn /P0 scn 0 0 50 50 re f /P0 SCN 0 0 40 40 re S";
            var paint = coloured ? 1 : Uncoloured;
            const string tile = "0 0 1 1 re f";
            var bytes = MiniPdf.Build(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents 4 0 R /Resources << /Pattern << /P0 5 0 R >> /ColorSpace << /P [/Pattern /DeviceGray] >> >> >>",
                string.Create(CultureInfo.InvariantCulture, $"<< /Length {page.Length} >>\nstream\n{page}\nendstream"),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"<< /PatternType 1 /PaintType {paint} /TilingType 1 /BBox [0 0 {step} {step}] /XStep {step} /YStep {step} /Resources << >> /Length {tile.Length} >>\nstream\n{tile}\nendstream"));
            using var document = SkiaTestRegistration.Open(bytes, null);
            var colorants = PdfDocumentColorants.GetPageColorants(document, 0);
            var marked = PdfDocumentTagged.GetMarkedContent(document, 0);
            return colorants is not null && marked is not null;
        });
}
