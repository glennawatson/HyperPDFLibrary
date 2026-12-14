// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Fonts;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Random page content, with fonts, images, graphics states and forms to name, renders and extracts or fails with a <see cref="PdfException"/>.</summary>
public sealed class ContentFuzzTests
{
    /// <summary>The pages rendered in one fuzz test; each opens, renders and extracts a document.</summary>
    private const int PageIterations = 150;

    /// <summary>Gets one-page documents whose content is token soup over a page with every kind of resource.</summary>
    private static Gen<byte[]> SoupPages { get; } = FuzzInputs.SyntaxSoup.Select(static content => MiniPdf.Build(
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 120 90] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> "
            + "/XObject << /Im1 6 0 R /Fm1 7 0 R >> /ExtGState << /GS1 8 0 R >> /Pattern << /P1 9 0 R >> /Shading << /Sh1 10 0 R >> >> >>",
        MiniPdf.Stream(string.Empty, Encoding.Latin1.GetString(content)),
        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        MiniPdf.Stream("/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8", "ÿ\0\0\0ÿ\0\0\0ÿÿÿÿ"),
        MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << /XObject << /Fm1 7 0 R >> >>", "0 0 5 5 re f /Fm1 Do"),
        "<< /Type /ExtGState /CA 0.5 /ca 0.5 /BM /Multiply /LW 3 /SMask /None >>",
        "<< /PatternType 2 /Shading 10 0 R >>",
        "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 100 0] /Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >> >>"));

    /// <summary>Gets one-page documents that draw text in a damaged embedded TrueType, OpenType CFF or bare CFF program.</summary>
    private static Gen<byte[]> DamagedFontPages { get; } = Gen.OneOf(
        FuzzInputs.Damaged(TestFont.Create()).Select(static program => FontPage(program, "FontFile2", string.Empty)),
        FuzzInputs.Damaged(TestCffFont.Create()).Select(static program => FontPage(program, "FontFile3", "/Subtype /Type1C")));

    /// <summary>Token soup page content renders with the managed renderer and extracts as text, or fails with a <see cref="PdfException"/>.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task RandomContentRendersAndExtracts() => SoupPages.SampleAsync(RendersAndExtractsAsync, iter: PageIterations);

    /// <summary>Text in a damaged embedded font program renders and extracts, or fails with a <see cref="PdfException"/>.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task DamagedEmbeddedFontsRenderAndExtract() => DamagedFontPages.SampleAsync(RendersAndExtractsAsync, iter: PageIterations);

    /// <summary>Renders a document's first page at one pixel per point. A page the renderer skips is not a failure.</summary>
    /// <param name="page">The opened document.</param>
    internal static void RenderFirstPage(RenderTestPage page)
    {
        PdfPageRenderer.GetPixelSize(PdfDocumentPages.GetPage(page.Document, 0), 0, 1F, out var width, out var height);
        var stride = width * RenderedImage.BytesPerPixel;
        var pixels = new byte[stride * height];
        _ = page.Renderer.Render(new(0, 1F, 0, 0, 0, PdfRenderFlags.None), new(pixels, width, height, stride));
    }

    /// <summary>Renders, extracts and reads the content of a document's first page. A <see cref="PdfException"/> is a pass.</summary>
    /// <param name="pdf">The document.</param>
    /// <returns>A task.</returns>
    private static async Task RendersAndExtractsAsync(byte[] pdf)
    {
        try
        {
            using var page = new RenderTestPage(pdf);
            RenderFirstPage(page);
            _ = await PdfDocumentText.GetTextPageAsync(page.Document, 0, CancellationToken.None);
            _ = PdfDocumentPageContent.GetPageContent(page.Document, 0);
        }
        catch (PdfException)
        {
            // A page the library refuses is a pass; any other exception fails the sample.
        }
    }

    /// <summary>Builds a page that draws text in an embedded program.</summary>
    /// <param name="program">The program.</param>
    /// <param name="fileKey">The descriptor key of the program.</param>
    /// <param name="fileEntries">Extra entries of the program stream.</param>
    /// <returns>The document.</returns>
    private static byte[] FontPage(byte[] program, string fileKey, string fileEntries) => FontTestDocument.Build(new()
    {
        Program = program,
        FileKey = fileKey,
        FileEntries = fileEntries,
        Content = "BT /F1 24 Tf 10 40 Td (The quick brown fox 0123) Tj ET",
    });
}
