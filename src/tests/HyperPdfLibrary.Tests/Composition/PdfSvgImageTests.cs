// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks reading SVG, the limits that keep hostile SVG out, and the vector content it draws.</summary>
public sealed partial class PdfSvgImageTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 300F;

    /// <summary>How far a position may be from the exact one.</summary>
    private const float Tolerance = 0.01F;

    /// <summary>The side of the rendered test pictures in points: 100 CSS pixels.</summary>
    private const int Side = 75;

    /// <summary>The largest difference a rendered colour channel may have.</summary>
    private const int ColorTolerance = 40;

    /// <summary>A picture of two halves, red on the left and blue on the right.</summary>
    private const string Halves = """<svg xmlns="http://www.w3.org/2000/svg" width="100" height="100" viewBox="0 0 10 10"><title>Two halves</title>"""
        + """<rect width="5" height="10" fill="red"/><rect x="5" width="5" height="10" fill="#0000ff"/></svg>""";

    /// <summary>A quarter of the way across a test picture, in points.</summary>
    private const int Quarter = Side / 4;

    /// <summary>Half way across a test picture, in points.</summary>
    private const int Middle = Side / 2;

    /// <summary>Three quarters of the way across a test picture, in points.</summary>
    private const int ThreeQuarters = Side * 3 / 4;

    /// <summary>A distance just inside the edge of a test picture, in points.</summary>
    private const int Edge = 2;

    /// <summary>The side of the viewport of the view box tests, in CSS pixels.</summary>
    private const float Viewport = 200F;

    /// <summary>The short side of the view box of the view box tests.</summary>
    private const float ShortSide = 50F;

    /// <summary>Where the path test's pen is after its horizontal line.</summary>
    private static readonly Vector2 AfterHorizontal = new(30F, 10F);

    /// <summary>Where the path test's pen is after its vertical line.</summary>
    private static readonly Vector2 AfterVertical = new(30F, 30F);

    /// <summary>Where the path test's pen is after its arc.</summary>
    private static readonly Vector2 AfterArc = new(20F, 40F);

    /// <summary>Red in a rendered pixel.</summary>
    private static readonly Rgb Red = new(255, 0, 0);

    /// <summary>Blue in a rendered pixel.</summary>
    private static readonly Rgb Blue = new(0, 0, 255);

    /// <summary>White in a rendered pixel.</summary>
    private static readonly Rgb White = new(255, 255, 255);

    /// <summary>The size comes from the width and height, with pixels three quarters of a point, and the title is read.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SizeAndTitleAreRead()
    {
        var image = PdfSvgImage.Parse(Halves);

        await Assert.That(image.Width).IsEqualTo(Side);
        await Assert.That(image.Height).IsEqualTo(Side);
        await Assert.That(image.Title).IsEqualTo("Two halves");
        await Assert.That(image.ToBlock().AlternativeText).IsEqualTo("Two halves");
    }

    /// <summary>A view box of another shape is fitted and centred, as <c>xMidYMid meet</c> asks.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ViewBoxesAreFittedAndCentred()
    {
        var image = PdfSvgImage.Parse("""<svg xmlns="http://www.w3.org/2000/svg" width="200" height="200" viewBox="0 0 100 50"/>""");
        var corner = Vector2.Transform(Vector2.Zero, image.Scene.ViewTransform);

        await Assert.That(corner.X).IsEqualTo(0F).Within(Tolerance);
        await Assert.That(corner.Y).IsEqualTo(ShortSide * SvgParser.PointsPerPixel).Within(Tolerance);
        await Assert.That(image.Scene.ViewClip).IsFalse();
    }

    /// <summary>A sliced view box fills the viewport and clips what falls outside.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SlicedViewBoxesClip()
    {
        var image = PdfSvgImage.Parse("""<svg xmlns="http://www.w3.org/2000/svg" width="200" height="200" viewBox="0 0 100 50" preserveAspectRatio="xMinYMin slice"/>""");
        var far = Vector2.Transform(new(0F, ShortSide), image.Scene.ViewTransform);

        await Assert.That(image.Scene.ViewClip).IsTrue();
        await Assert.That(far.Y).IsEqualTo(Viewport * SvgParser.PointsPerPixel).Within(Tolerance);
    }

    /// <summary>A document type declaration is refused, so no entity can be expanded.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DoctypesAreRefused()
    {
        const string Bomb = """<?xml version="1.0"?><!DOCTYPE svg [<!ENTITY a "aaaaaaaaaa"><!ENTITY b "&a;&a;&a;&a;">]><svg xmlns="http://www.w3.org/2000/svg"><text>&b;</text></svg>""";

        await Assert.That(static () => PdfSvgImage.Parse(Bomb)).Throws<FormatException>();
    }

    /// <summary>SVG with more elements than the options allow is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OversizedSvgIsRefused()
    {
        var svg = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\">");
        for (var i = 0; i < Side; i++)
        {
            _ = svg.Append("<rect width=\"1\" height=\"1\"/>");
        }

        _ = svg.Append("</svg>");
        var options = new PdfSvgOptions { MaximumElements = Middle };

        await Assert.That(() => PdfSvgImage.Parse(svg.ToString(), options)).Throws<FormatException>();
    }

    /// <summary>Outside references, images, scripts and filters are skipped with a warning and never fetched or run.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UnsupportedContentIsReported()
    {
        const string Svg = """
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="10" height="10">
              <script>alert(1)</script>
              <image href="https://example.com/a.png" width="5" height="5"/>
              <use href="https://example.com/b.svg#shape"/>
              <rect width="5" height="5" filter="url(#blur)"/>
            </svg>
            """;

        var image = PdfSvgImage.Parse(Svg);
        var warnings = string.Join("\n", image.Warnings);

        await Assert.That(warnings).Contains("script");
        await Assert.That(warnings).Contains("image");
        await Assert.That(warnings).Contains("never fetched");
        await Assert.That(warnings).Contains("filter");
        await Assert.That(image.Scene.Items.Count).IsEqualTo(1);
    }

    /// <summary>Path data with relative commands, smooth curves and arcs is read into absolute moves, lines and curves.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PathDataIsRead()
    {
        var segments = new List<SvgSegment>();
        var budget = 100;

        var ok = SvgPathData.Read("M10 10 h 20 v20 a10 10 0 0 1 -10 10 q -5 0 -10 -5 t -5 -5 z", segments, ref budget);

        await Assert.That(ok).IsTrue();
        await Assert.That(segments[1].End).IsEqualTo(AfterHorizontal);
        await Assert.That(segments[2].End).IsEqualTo(AfterVertical);
        await Assert.That(segments.Exists(static s => s.Kind == SvgSegmentKind.Cubic && Vector2.Distance(s.End, AfterArc) < Tolerance)).IsTrue();
        await Assert.That(segments[^1].Kind).IsEqualTo(SvgSegmentKind.Close);
    }

    /// <summary>A picture drawn twice in one document is written once, as a vector form both places share.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PicturesAreWrittenOnce()
    {
        var image = PdfSvgImage.Parse(Halves);
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, image.ToBlock(), image.ToBlock());

        var (pdf, _) = await CompositionKit.WriteAsync(creator, composition, null);
        using var document = PdfDocumentReader.Open(pdf, null);
        var page = PdfDocumentPages.GetPage(document, 0);

        var pictures = page.Resources!.GetDictionary(KnownName.XObject)!;

        await Assert.That(pictures.Count).IsEqualTo(1);
        await Assert.That(pictures.GetStream(pictures.GetKeyAt(0))!.Dictionary.IsName(KnownName.Subtype, KnownName.Form)).IsTrue();
    }

    /// <summary>Fills render in the colours and places the SVG gives them.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FillsRenderInPlace()
    {
        var pixels = await RenderAsync(Halves);

        await Assert.That(pixels.IsNear(Left(Quarter), Top(Middle), Red, ColorTolerance)).IsTrue().Because(pixels.Describe(Left(Quarter), Top(Middle)));
        await Assert.That(pixels.IsNear(Left(ThreeQuarters), Top(Middle), Blue, ColorTolerance)).IsTrue().Because(pixels.Describe(Left(ThreeQuarters), Top(Middle)));
    }

    /// <summary>A clip path keeps the fill inside it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ClipPathsRender()
    {
        const string Svg = """<svg xmlns="http://www.w3.org/2000/svg" width="100" height="100">"""
            + """<clipPath id="c"><circle cx="50" cy="50" r="30"/></clipPath><rect width="100" height="100" fill="red" clip-path="url(#c)"/></svg>""";

        var pixels = await RenderAsync(Svg);

        await Assert.That(pixels.IsNear(Left(Middle), Top(Middle), Red, ColorTolerance)).IsTrue();
        await Assert.That(pixels.IsNear(Left(Edge), Top(Edge), White, ColorTolerance)).IsTrue();
    }

    /// <summary>A linear gradient runs from its first colour to its last across the shape.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task GradientsRender()
    {
        const string Svg = """
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="100">
              <linearGradient id="g"><stop offset="0" stop-color="red"/><stop offset="1" stop-color="blue"/></linearGradient>
              <rect width="100" height="100" fill="url(#g)"/>
            </svg>
            """;

        var pixels = await RenderAsync(Svg);

        await Assert.That(pixels.IsNear(Left(Edge), Top(Middle), Red, ColorTolerance)).IsTrue().Because(pixels.Describe(Left(Edge), Top(Middle)));
        await Assert.That(pixels.IsNear(Left(Side - Edge), Top(Middle), Blue, ColorTolerance)).IsTrue().Because(pixels.Describe(Left(Side - Edge), Top(Middle)));
    }

    /// <summary>Gets the pixel x of a distance from the picture's left edge.</summary>
    /// <param name="x">The distance in points.</param>
    /// <returns>The pixel x.</returns>
    private static int Left(int x) => (int)CompositionKit.Margin + x;

    /// <summary>Gets the pixel y of a distance below the picture's top edge.</summary>
    /// <param name="y">The distance in points.</param>
    /// <returns>The pixel y.</returns>
    private static int Top(int y) => (int)CompositionKit.Margin + y;

    /// <summary>Composes a page holding one picture at the top left of the text area and renders it at one pixel per point.</summary>
    /// <param name="svg">The picture.</param>
    /// <returns>The pixels.</returns>
    private static async Task<RenderedImage> RenderAsync(string svg)
    {
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, PdfSvgImage.Parse(svg).ToBlock());
        var (pdf, _) = await CompositionKit.WriteAsync(creator, composition, null);
        using var page = new RenderTestPage(pdf);
        PdfPageRenderer.GetPixelSize(PdfDocumentPages.GetPage(page.Document, 0), 0, 1F, out var width, out var height);
        return page.RenderTile(new(0, 1F, 0, 0, 0, PdfRenderFlags.None), width, height);
    }
}
