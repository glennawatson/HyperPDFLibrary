// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the plate names that survive clipping, painting, and repeated uses of a spot color.</summary>
public sealed class PageColorantCollectorFuzzTests
{
    /// <summary>The process plate names in printing order.</summary>
    private static readonly string[] ProcessNames = ["Cyan", "Magenta", "Yellow", "Black"];

    /// <summary>Only process plates with ink are listed, followed by the distinct painted spot plates in order.</summary>
    [Test]
    public void PaintedProcessAndSpotColorsHaveStableOrder() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Byte).Sample(static (mask, spot, suffix) =>
        {
            var components = Enumerable.Range(0, ProcessNames.Length).Select(index => (mask >> index) & 1).ToArray();
            var spotName = $"Spot{suffix}";
            var tint = spot ? 1 : 0;
            const string rectangle = "0 0 1 1 re f";
            var spotPaint = $"/Custom cs {tint} sc {rectangle}";
            var pdf = new RenderTestPdf(1, 1)
            {
                Resources = $"/ColorSpace << /Custom [/Separation /{spotName} /DeviceRGB << /FunctionType 2 /Domain [0 1] /C0 [1 1 1] /C1 [1 0 0] /N 1 >>] >>",
                Content = $"q /Artifact BMC 0 0 1 1 re W n {spotPaint} {string.Join(' ', components)} k {rectangle} {spotPaint} EMC Q",
            };
            using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
            var seen = PdfDocumentColorants.GetPageColorants(document, 0);
            var expected = ProcessNames.Where((_, i) => components[i] != 0).Select(static name => new PdfColorant(name, PdfColorantKind.Process)).ToList();
            if (spot)
            {
                expected.Add(new(spotName, PdfColorantKind.Spot));
            }

            return seen.SequenceEqual(expected);
        });
}
