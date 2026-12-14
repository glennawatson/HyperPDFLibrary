// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks vector figures with generated geometry, paint references, clipping and viewport sizes.</summary>
public sealed class PdfSvgImageFuzzTests
{
    /// <summary>The page height available for the illustration.</summary>
    private const int PageHeight = 400;

    /// <summary>Number of illustrations to lay out.</summary>
    private const int Samples = 12;

    /// <summary>Rounding allowed when a viewport is rescaled from points.</summary>
    private const float SizeTolerance = 0.00001F;

    /// <summary>The picture fits its column without distortion and preserves its title as the alternative text on the figure.</summary>
    /// <param name="cancellationToken">Cancels composition.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task FiguresFitWithoutChangingAspectRatio(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).SampleAsync(
            async (number, linear, tagged) =>
            {
                var side = number + 1;
                var gradient = linear ? "linearGradient" : "radialGradient";
                var title = $"Vector{number}";
                var xml = $"""
                    <svg xmlns="http://www.w3.org/2000/svg" width="{side}pt" height="{side}pt" viewBox="0 0 100 100">
                      <title>{title}</title><defs><{gradient} id="g"><stop stop-color="red"/><stop offset="100%" stop-color="blue"/></{gradient}>
                      <clipPath id="clip"><circle cx="50" cy="50" r="40"/></clipPath><symbol id="dot"><ellipse rx="5" ry="3"/></symbol></defs>
                      <g transform="translate(1 1) rotate(10)" clip-path="url(#clip)" fill="url(#g)" stroke="black" stroke-dasharray="2 1">
                      <rect width="30" height="50" rx="2"/><line x2="20" y2="15"/><polygon points="0 0 10 0 10 10"/>
                      <polyline points="0 0 10 0 10 10"/><path d="M1 1 h20 v10 l5 5 q5 2 5 5 t5 5 c1 1 2 2 4 4 s1 1 2 2 a3 4 0 0 1 5 5z"/></g>
                      <use href="#dot" x="30" y="30"/><text x="5" y="20" font-size="8">{title}</text><unknown/>
                    </svg>
                    """;
                var image = linear ? PdfSvgImage.Parse(xml) : PdfSvgImage.Parse(xml, PdfSvgOptions.Default);
                var creator = CompositionKit.CreateCreator(tagged);
                var size = image.Measure(new(1, PageHeight, CompositionKit.CreateStyles(creator)));
                await Assert.That(size.Width).IsEqualTo(1F).Within(SizeTolerance);
                await Assert.That(size.Height).IsEqualTo(size.Width);
                await Assert.That(image.Width).IsEqualTo(image.Height);
                await Assert.That(image.ToBlock().AlternativeText).IsEqualTo(title);
                await Assert.That(image.Warnings.Any(static warning => warning.Contains("unknown", StringComparison.Ordinal))).IsTrue();
                var composition = CompositionKit.Compose(creator, PageHeight, image.ToBlock());
                var report = await PdfComposer.ComposeAsync(creator, composition, null, cancellationToken);
                using var output = PdfDocumentReader.Open(creator.ToArray(), null);
                await Assert.That(output.PageCount).IsEqualTo(report.PageCount);
                await Assert.That(report.Diagnostics).IsEmpty();
            },
            iter: Samples);
}
