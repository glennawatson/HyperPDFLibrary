// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Examples;

/// <summary>Creates a PDF with bundled fonts, raster images and flow blocks, then renders it to PNG on the CPU.</summary>
public static class EndToEndExample
{
    /// <summary>The banner image width in pixels.</summary>
    private const int BannerWidth = 240;

    /// <summary>The banner image height in pixels.</summary>
    private const int BannerHeight = 80;

    /// <summary>The banner display width in PDF points.</summary>
    private const float BannerDisplayWidth = 240F;

    /// <summary>The banner background red channel.</summary>
    private const byte BannerBgRed = 30;

    /// <summary>The banner background green channel.</summary>
    private const byte BannerBgGreen = 64;

    /// <summary>The banner background blue channel.</summary>
    private const byte BannerBgBlue = 124;

    /// <summary>The banner accent red channel.</summary>
    private const byte BannerAccentRed = 72;

    /// <summary>The banner accent green channel.</summary>
    private const byte BannerAccentGreen = 149;

    /// <summary>The banner accent blue channel.</summary>
    private const byte BannerAccentBlue = 239;

    /// <summary>The accent bar inset in pixels.</summary>
    private const int AccentInset = 12;

    /// <summary>The accent bar width in pixels.</summary>
    private const int AccentWidth = 48;

    /// <summary>The rule thickness in PDF points.</summary>
    private const float RuleThickness = 1.5F;

    /// <summary>The rule colour red channel in [0, 1].</summary>
    private const float RuleRed = 0.2F;

    /// <summary>The rule colour green channel in [0, 1].</summary>
    private const float RuleGreen = 0.35F;

    /// <summary>The rule colour blue channel in [0, 1].</summary>
    private const float RuleBlue = 0.6F;

    /// <summary>The proportional weight of the description column.</summary>
    private const float DescriptionWeight = 3F;

    /// <summary>The fixed width of the status column in points.</summary>
    private const float StatusColumnWidth = 90F;

    /// <summary>The status text in the summary table.</summary>
    private const string StatusReady = "Ready";

    /// <summary>The rendering scale in device pixels per PDF point.</summary>
    private const float RenderScale = 2F;

    /// <summary>The number of bytes per BGRA32 pixel.</summary>
    private const int BytesPerPixel = 4;

    /// <summary>The number of bytes in an RGB pixel.</summary>
    private const int RgbBytes = 3;

    /// <summary>Creates a multi-block PDF document in memory, reads back its text, and renders its first page to a PNG image.</summary>
    /// <param name="cancellationToken">A token used to cancel asynchronous reading and rendering.</param>
    /// <returns>The generated PDF bytes, extracted text, and rendered first-page PNG bytes.</returns>
    /// <exception cref="InvalidOperationException">The first page could not be rendered.</exception>
    public static async ValueTask<EndToEndExampleReport> RunAsync(CancellationToken cancellationToken)
    {
        var pdfBytes = CreateDocumentBytes(cancellationToken);
        var drawing = new PdfDrawingServices(new PdfRenderBackendRegistration().UseManaged());
        using var document = await PdfDocumentReader.OpenWithAsync(
            new MemoryPdfByteSource(pdfBytes),
            ownsSource: true,
            new() { DrawingServices = drawing },
            cancellationToken).ConfigureAwait(false);

        var textPage = await PdfDocumentText.GetTextPageAsync(document, 0, cancellationToken).ConfigureAwait(false);
        var page = PdfDocumentPages.GetPage(document, 0);
        PdfPageRenderer.GetPixelSize(page, 0, RenderScale, out var width, out var height);
        var stride = checked(width * BytesPerPixel);
        var length = checked(height * stride);
        var pixels = ArrayPool<byte>.Shared.Rent(length);

        try
        {
            using var renderer = new PdfPageRenderer(document);
            var rendered = await renderer.RenderAsync(
                new(0, RenderScale, 0, 0, 0, PdfRenderFlags.Annotations),
                pixels.AsMemory(0, length),
                width,
                height,
                stride,
                cancellationToken).ConfigureAwait(false);
            if (!rendered)
            {
                throw new InvalidOperationException("The first page could not be rendered.");
            }

            var pngBytes = PdfRasterFiles.EncodePremultipliedBgra(pixels.AsSpan(0, length), width, height, stride, cancellationToken);
            return new(pdfBytes, document.PageCount, textPage.Text, pngBytes, width, height);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(pixels);
        }
    }

    /// <summary>Creates the sample PDF document in memory using <see cref="PdfDocumentCreator"/> and <see cref="PdfTextFlow"/>.</summary>
    /// <param name="cancellationToken">A token used to cancel image encoding and layout.</param>
    /// <returns>The saved PDF bytes.</returns>
    public static byte[] CreateDocumentBytes(CancellationToken cancellationToken)
    {
        var creator = new PdfDocumentCreator(new() { Title = "HyperPdfLibrary End-to-End Example", Author = "HyperPdfLibrary", Language = "en-AU", Tagged = true, UaClaim = PdfUaConformance.Part2 });
        var style = PdfFlowTableStyle.Report;
        var footerRule = new PdfStroke(RuleRed, RuleGreen, RuleBlue, RuleThickness);
        var footer = new PdfPageBand([new PdfPageBandText("HyperPdfLibrary"), new PdfPageBandText("Page {page} of {pages}") { Alignment = PdfTableAlignment.Right }]) { Rule = footerRule };
        var options = creator.CreateFlowOptions(PdfBundledFontFamily.Sans, PdfBundledFontFamily.Serif) with
        {
            BodyColor = style.BodyTextColor,
            HeadingColor = style.HeaderBackground,
            Outline = true,
            PageTemplate = new() { Footer = footer },
        };
        var bannerImage = CreateBannerImage(creator, cancellationToken);

        PdfFlowBlock[] blocks =
        [
            new PdfFlowHeading(1, "HyperPdfLibrary End-to-End Report"),
            new PdfFlowRule { Thickness = RuleThickness, Color = new(RuleRed, RuleGreen, RuleBlue) },
            new PdfFlowParagraph("This document was created with PdfDocumentCreator and PdfTextFlow, including a raster image, a horizontal rule, and an available-width table."),
            new PdfFlowImage(bannerImage, "Decorative blue banner", BannerDisplayWidth) { Alignment = PdfTableAlignment.Center, Fit = PdfFlowImageFit.ScaleToPage },
            new PdfFlowHeading(1, "Component Status"),
            CreateSummaryTable(cancellationToken).WithStyle(style, cancellationToken),
        ];

        _ = PdfTextFlow.Add(creator, blocks, options, cancellationToken);
        return creator.ToArray();
    }

    /// <summary>Embeds a banner made from packed RGB pixels.</summary>
    /// <param name="creator">The PDF document creator.</param>
    /// <param name="cancellationToken">A token used to cancel image encoding.</param>
    /// <returns>The embedded PDF image handle.</returns>
    private static PdfCreatedImage CreateBannerImage(PdfDocumentCreator creator, CancellationToken cancellationToken)
    {
        ReadOnlySpan<byte> background = [BannerBgRed, BannerBgGreen, BannerBgBlue];
        ReadOnlySpan<byte> accent = [BannerAccentRed, BannerAccentGreen, BannerAccentBlue];
        var pixels = new byte[BannerWidth * BannerHeight * RgbBytes];
        const int stride = BannerWidth * RgbBytes;
        for (var y = 0; y < BannerHeight; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = pixels.AsSpan(y * stride, stride);
            var inside = y is >= AccentInset and < BannerHeight - AccentInset;
            for (var x = 0; x < BannerWidth; x++)
            {
                var color = inside && x is >= AccentInset and < AccentInset + AccentWidth ? accent : background;
                color.CopyTo(row[(x * RgbBytes)..]);
            }
        }

        return creator.AddRaster(new(PdfRasterFormat.Rgb24, BannerWidth, BannerHeight, pixels), PdfImageOptions.Default, cancellationToken);
    }

    /// <summary>Builds a sample <see cref="PdfFlowTable"/> that fills the available content width.</summary>
    /// <param name="cancellationToken">Cancels the conversion between records.</param>
    /// <returns>The configured flow table.</returns>
    private static PdfFlowTable CreateSummaryTable(CancellationToken cancellationToken)
    {
        ComponentSummary[] components =
        [
            new("PdfDocumentCreator", "Creates PDF 1.7 / 2.0 documents with bundled fonts and tagged structure."),
            new("PdfTextFlow", "Flows headings, paragraphs, rules, images, code blocks, and tables across pages."),
            new("PdfPageRenderer", "Renders PDF pages to premultiplied BGRA pixel buffers on the CPU."),
        ];
        return PdfFlowTable.FromRecords(
            components,
            [
                new("Component", static row => row.Component),
                new("Description", static row => row.Description) { Width = PdfTableColumnWidth.Proportional(DescriptionWeight) },
                new("Status", static _ => StatusReady) { Width = PdfTableColumnWidth.Fixed(StatusColumnWidth) },
            ],
            cancellationToken);
    }

    /// <summary>Describes a component in the example's summary table.</summary>
    /// <param name="Component">The component's name.</param>
    /// <param name="Description">What the component does.</param>
    [DebuggerDisplay("{Component}")]
    private sealed record ComponentSummary(string Component, string Description);
}
