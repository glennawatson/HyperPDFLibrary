// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Rendering;

/// <summary>Whole pages drawn straight to PNG with <see cref="PdfPageRenderer.RenderPng"/> and its async forms.</summary>
public sealed class PagePngTests
{
    /// <summary>The width of the portrait test page in points.</summary>
    private const float PortraitWidth = 144F;

    /// <summary>The height of the portrait test page in points.</summary>
    private const float PortraitHeight = 216F;

    /// <summary>The width of the landscape test page in points.</summary>
    private const float LandscapeWidth = 300F;

    /// <summary>The height of the landscape test page in points.</summary>
    private const float LandscapeHeight = 100F;

    /// <summary>The inset of the filled box on each page.</summary>
    private const float BoxInset = 20F;

    /// <summary>A print resolution.</summary>
    private const float PrintDpi = 144F;

    /// <summary>Points in one inch.</summary>
    private const float PointsPerInch = 72F;

    /// <summary>The offset of the width in a PNG file: the signature, the chunk length and the chunk type come first.</summary>
    private const int WidthOffset = 16;

    /// <summary>The offset of the height in a PNG file.</summary>
    private const int HeightOffset = 20;

    /// <summary>The offset of the colour type in a PNG file.</summary>
    private const int ColorTypeOffset = 25;

    /// <summary>The PNG colour type of RGB without alpha.</summary>
    private const byte Rgb = 2;

    /// <summary>The PNG colour type of RGB with alpha.</summary>
    private const byte RgbAlpha = 6;

    /// <summary>The bytes of a premultiplied BGRA pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>One half, for the middle of a page.</summary>
    private const float Half = 0.5F;

    /// <summary>The number of pages in the test document.</summary>
    private const int PageCount = 3;

    /// <summary>Each page of a multi-page document becomes a PNG whose size is the page size times the resolution.</summary>
    /// <param name="dpi">The resolution.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PointsPerInch)]
    [Arguments(PrintDpi)]
    public async Task EachPageMatchesItsSizeAndResolution(float dpi)
    {
        using var page = new RenderTestPage(CreateDocument());
        var options = PdfPngOptions.Default with { Dpi = dpi };
        (float Width, float Height)[] sizes = [(PortraitWidth, PortraitHeight), (LandscapeWidth, LandscapeHeight), (PortraitWidth, PortraitHeight)];

        await Assert.That(page.Document.PageCount).IsEqualTo(PageCount);
        for (var index = 0; index < PageCount; index++)
        {
            var png = await page.Renderer.RenderPngAsync(index, options, CancellationToken.None);
            var scale = dpi / PointsPerInch;
            await Assert.That(ReadWidth(png)).IsEqualTo((int)MathF.Ceiling(sizes[index].Width * scale));
            await Assert.That(ReadHeight(png)).IsEqualTo((int)MathF.Ceiling(sizes[index].Height * scale));
        }
    }

    /// <summary>The PNG holds the same pixels the renderer draws, so shapes and text look as they do on screen.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PngMatchesTheRenderer()
    {
        var (png, expected) = RenderBothWays();

        await Assert.That(png.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(png[ColorTypeOffset]).IsEqualTo(Rgb);
    }

    /// <summary>A transparent preview keeps an alpha channel and leaves unpainted pixels clear; the default is an opaque white page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TransparentLeavesUnpaintedPixelsClear()
    {
        const int middle = (((int)(PortraitHeight * Half) * (int)PortraitWidth) + (int)(PortraitWidth * Half)) * PixelBytes;
        using var page = new RenderTestPage(CreateDocument());
        var opaque = await page.Renderer.RenderPngAsync(0, PdfPngOptions.Default, CancellationToken.None);
        var clear = await page.Renderer.RenderPngAsync(0, PdfPngOptions.Default with { Transparent = true }, CancellationToken.None);
        var pixels = RenderTransparentPixels();

        await Assert.That(opaque[ColorTypeOffset]).IsEqualTo(Rgb);
        await Assert.That(clear[ColorTypeOffset]).IsEqualTo(RgbAlpha);
        await Assert.That(pixels[PixelBytes - 1]).IsEqualTo((byte)0);
        await Assert.That(pixels[middle + PixelBytes - 1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>The stream form writes the same bytes and leaves the stream open.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task WritesToAStream()
    {
        using var page = new RenderTestPage(CreateDocument());
        await using var stream = new MemoryStream();
        await page.Renderer.WritePngAsync(1, PdfPngOptions.Default, stream, CancellationToken.None);
        var expected = await page.Renderer.RenderPngAsync(1, PdfPngOptions.Default, CancellationToken.None);

        await Assert.That(stream.CanWrite).IsTrue();
        await Assert.That(stream.ToArray().AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>A page that does not exist, a bad resolution and a disposed renderer are refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task InvalidRequestsThrow()
    {
        PdfPageRenderer renderer;
        using (var page = new RenderTestPage(CreateDocument()))
        {
            renderer = page.Renderer;
            await Assert.That(() => renderer.RenderPngAsync(-1, PdfPngOptions.Default, CancellationToken.None).AsTask()).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => renderer.RenderPngAsync(PageCount, PdfPngOptions.Default, CancellationToken.None).AsTask()).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => renderer.RenderPngAsync(0, PdfPngOptions.Default with { Dpi = 0F }, CancellationToken.None).AsTask()).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => renderer.RenderPngAsync(0, null!, CancellationToken.None).AsTask()).Throws<ArgumentNullException>();
        }

        await Assert.That(() => renderer.RenderPngAsync(0, PdfPngOptions.Default, CancellationToken.None).AsTask()).Throws<ObjectDisposedException>();
    }

    /// <summary>Draws the first page with the synchronous <see cref="PdfPageRenderer.RenderPng"/>, and again through the renderer and the PNG encoder.</summary>
    /// <returns>The PNG from each route.</returns>
    private static (byte[] Png, byte[] Expected) RenderBothWays()
    {
        const float scale = PrintDpi / PointsPerInch;
        using var page = new RenderTestPage(CreateDocument());
        var png = page.Renderer.RenderPng(0, PdfPngOptions.Default with { Dpi = PrintDpi, Flags = PdfRenderFlags.None }, CancellationToken.None);
        PdfPageRenderer.GetPixelSize(PdfDocumentPages.GetPage(page.Document, 0), 0, scale, out var width, out var height);
        var pixels = new byte[width * height * PixelBytes];
        _ = page.Renderer.Render(new(0, scale, 0, 0, 0, PdfRenderFlags.None), new(pixels, width, height, width * PixelBytes));
        return (png, PdfRasterFiles.EncodePremultipliedBgra(pixels, width, height, width * PixelBytes, CancellationToken.None));
    }

    /// <summary>Renders the first page at one pixel per point with a transparent background.</summary>
    /// <returns>The premultiplied BGRA pixels.</returns>
    private static byte[] RenderTransparentPixels()
    {
        using var page = new RenderTestPage(CreateDocument());
        var pixels = new byte[(int)PortraitWidth * (int)PortraitHeight * PixelBytes];
        _ = page.Renderer.Render(new(0, 1F, 0, 0, 0, PdfRenderFlags.TransparentBackground), new(pixels, (int)PortraitWidth, (int)PortraitHeight, (int)PortraitWidth * PixelBytes));
        return pixels;
    }

    /// <summary>Creates a three-page document with pages of two sizes, each with a box inset from the edges.</summary>
    /// <returns>The document.</returns>
    private static byte[] CreateDocument()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        AddPage(creator, PortraitWidth, PortraitHeight);
        AddPage(creator, LandscapeWidth, LandscapeHeight);
        AddPage(creator, PortraitWidth, PortraitHeight);
        return creator.ToArray();
    }

    /// <summary>Adds a page with a blue box inset from its edges.</summary>
    /// <param name="creator">The document.</param>
    /// <param name="width">The page width.</param>
    /// <param name="height">The page height.</param>
    private static void AddPage(PdfDocumentCreator creator, float width, float height)
    {
        var canvas = creator.BeginPage(width, height);
        canvas.FillRectangle(0F, 0F, 1F, BoxInset, BoxInset, width - BoxInset - BoxInset, height - BoxInset - BoxInset);
        _ = canvas.Finish();
    }

    /// <summary>Reads a PNG's width.</summary>
    /// <param name="png">The file.</param>
    /// <returns>The width in pixels.</returns>
    private static int ReadWidth(byte[] png) => BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(WidthOffset));

    /// <summary>Reads a PNG's height.</summary>
    /// <param name="png">The file.</param>
    /// <returns>The height in pixels.</returns>
    private static int ReadHeight(byte[] png) => BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(HeightOffset));
}
