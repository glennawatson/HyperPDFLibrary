// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Xml;
using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Metadata;
using HyperPdfLibrary.Tests.Composition;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Random SVG, MathML and XMP: each parses or is refused with the documented exception, and SVG that parses draws on a page.</summary>
public sealed class MarkupFuzzTests
{
    /// <summary>The height of the page a picture is composed on.</summary>
    private const float PageHeight = 300F;

    /// <summary>The pictures composed and rendered in one fuzz test; each writes and renders a document.</summary>
    private const int RenderIterations = 60;

    /// <summary>The most elements in a generated picture or formula.</summary>
    private const int MaximumElements = 24;

    /// <summary>The weight of shaped markup against random text.</summary>
    private const int ShapedWeight = 4;

    /// <summary>The start of an XMP packet up to the properties.</summary>
    private const string XmpStart =
        "<?xpacket begin=\"\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?><x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"
        + "<rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\" "
        + "xmlns:pdf=\"http://ns.adobe.com/pdf/1.3/\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\">";

    /// <summary>The end of an XMP packet after the properties.</summary>
    private const string XmpEnd = "</rdf:Description></rdf:RDF></x:xmpmeta><?xpacket end=\"w\"?>";

    /// <summary>The SVG elements a picture is made of.</summary>
    private static readonly string[] SvgElements =
    [
        "rect", "circle", "ellipse", "line", "polyline", "polygon", "path", "g", "text", "tspan", "use", "defs", "clipPath",
        "linearGradient", "radialGradient", "stop", "pattern", "mask", "symbol", "image", "style", "title", "unknown",
    ];

    /// <summary>The SVG attributes, with valid, odd and broken values.</summary>
    private static readonly string[] SvgAttributes =
    [
        "x=\"10\"", "y=\"-5\"", "width=\"50\"", "height=\"0\"", "width=\"-3\"", "r=\"20\"", "rx=\"1e30\"", "cx=\"NaN\"", "cy=\"40%\"",
        "points=\"0,0 10,10 20 5\"", "points=\"1,\"", "d=\"M0 0 L10 10 Z\"", "d=\"M10 10 A 5 5 0 1 1 20 20 Q 1 2 3 4 T 5 6 C 1 2 3 4 5 6 S 1 2 3 4 z\"",
        "d=\"M 1e400 0 l\"", "d=\"Z Z M\"", "fill=\"red\"", "fill=\"#0f0\"", "fill=\"url(#g)\"", "fill=\"url(#missing)\"", "stroke=\"rgb(1,2,300)\"",
        "stroke-width=\"-1\"", "stroke-dasharray=\"0 0\"", "stroke-dasharray=\"1,2,3\"", "opacity=\"2\"", "transform=\"rotate(45) scale(0)\"",
        "transform=\"matrix(1 2 3 4 5\"", "transform=\"skewX(90)\"", "id=\"g\"", "id=\"c\"", "href=\"#g\"", "clip-path=\"url(#c)\"",
        "mask=\"url(#g)\"", "offset=\"0.5\"", "stop-color=\"blue\"", "viewBox=\"0 0 0 0\"", "viewBox=\"0 0 100 100\"", "font-size=\"1e9\"",
        "style=\"fill:green;stroke:none\"", "gradientTransform=\"scale(0)\"", "patternUnits=\"userSpaceOnUse\"",
    ];

    /// <summary>The ways an element ends, with {name} for its name: empty, with text, with a child, or with a broken close.</summary>
    private static readonly string[] ElementEndings = ["/>", ">x+1</{name}>", "><{name}/></{name}>", "></{name}"];

    /// <summary>The XMP property values, well formed and not.</summary>
    private static readonly string[] XmpValues =
        ["<rdf:Alt><rdf:li xml:lang=\"x-default\">t</rdf:li></rdf:Alt>", "<rdf:Seq><rdf:li>a</rdf:li></rdf:Seq>", "2024-02-30T25:61", "3", string.Empty, "<rdf:Bag/>"];

    /// <summary>The MathML elements a formula is made of.</summary>
    private static readonly string[] MathElements =
    [
        "mrow", "mi", "mn", "mo", "mfrac", "msqrt", "mroot", "msub", "msup", "msubsup", "munder", "mover", "munderover",
        "mtable", "mtr", "mtd", "mtext", "mspace", "mstyle", "menclose", "mfenced", "semantics", "annotation", "none", "bogus",
    ];

    /// <summary>Gets an SVG picture of random nested elements and attributes, sometimes broken.</summary>
    private static Gen<string> SvgSoup { get; } =
        Element(SvgElements, SvgAttributes).Array[0, MaximumElements].Select(static elements =>
            $"""<svg xmlns="http://www.w3.org/2000/svg" width="100" height="100">{string.Concat(elements)}</svg>""");

    /// <summary>Gets a MathML formula of random nested elements and text.</summary>
    private static Gen<string> MathSoup { get; } =
        Element(MathElements, ["mathvariant=\"bold\"", "linethickness=\"0\"", "open=\"(\"", "stretchy=\"true\"", "columnalign=\"left\""])
            .Array[0, MaximumElements]
            .Select(static elements => $"""<math xmlns="http://www.w3.org/1998/Math/MathML">{string.Concat(elements)}</math>""");

    /// <summary>Gets an XMP packet with random properties, values and nesting.</summary>
    private static Gen<string> XmpSoup { get; } =
        Gen.Select(
            Gen.OneOf("dc:title", "dc:creator", "xmp:CreateDate", "pdf:Producer", "pdfaid:part", "pdfaid:conformance", "x:bogus", "rdf:li"),
            Gen.OneOf(XmpValues))
            .Array[0, MaximumElements]
            .Select(static properties =>
                $"{XmpStart}{string.Concat(properties.Select(static property => $"<{property.Item1}>{property.Item2}</{property.Item1}>"))}{XmpEnd}");

    /// <summary>Random text and SVG soup parse as a picture or fail with a <see cref="FormatException"/>.</summary>
    [Test]
    public void SvgParsesOrIsRefused() =>
        Gen.Frequency((1, Gen.String), (ShapedWeight, SvgSoup)).Sample(static svg =>
        {
            try
            {
                _ = PdfSvgImage.Parse(svg);
            }
            catch (FormatException)
            {
                // The documented refusal of text that is not SVG the reader takes.
            }
        });

    /// <summary>Any SVG soup that parses composes onto a page that saves, reopens and renders.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task ParsedSvgDrawsOnAPage() =>
        SvgSoup.SampleAsync(
            static async svg =>
            {
                PdfSvgImage picture;
                try
                {
                    picture = PdfSvgImage.Parse(svg);
                }
                catch (FormatException)
                {
                    return;
                }

                var creator = CompositionKit.CreateCreator(false);
                var composition = CompositionKit.Compose(creator, PageHeight, picture.ToBlock());
                var (pdf, _) = await CompositionKit.WriteAsync(creator, composition, null);
                using var page = new RenderTestPage(pdf);
                ContentFuzzTests.RenderFirstPage(page);
            },
            iter: RenderIterations);

    /// <summary>Random text and MathML soup parse as a formula or fail with a <see cref="FormatException"/>.</summary>
    [Test]
    public void MathMLParsesOrIsRefused() =>
        Gen.Frequency((1, Gen.String), (ShapedWeight, MathSoup)).Sample(static mathML =>
        {
            try
            {
                _ = PdfMath.FromMathML(mathML);
            }
            catch (FormatException)
            {
                // The documented refusal of text that is not MathML the reader takes.
            }
        });

    /// <summary>Random bytes and XMP soup parse as document metadata without throwing.</summary>
    [Test]
    public void XmpMetadataParses() =>
        Gen.Frequency((1, FuzzInputs.Bytes), (ShapedWeight, XmpSoup.Select(Encoding.UTF8.GetBytes))).Sample(static packet =>
        {
            _ = XmpParser.Parse(packet, CancellationToken.None);
        });

    /// <summary>Random bytes and XMP soup read as a PDF/A metadata packet without throwing, or as an XML tree with only an <see cref="XmlException"/>.</summary>
    [Test]
    public void ConformanceXmpReads() =>
        Gen.Frequency((1, FuzzInputs.Bytes), (ShapedWeight, XmpSoup.Select(Encoding.UTF8.GetBytes))).Sample(static packet =>
        {
            _ = PdfAXmpPacketReader.Read(packet);
            try
            {
                _ = PdfAXmlTreeReader.Read(packet);
            }
            catch (XmlException)
            {
                // The documented refusal of a packet that is not well-formed XML.
            }
        });

    /// <summary>Gets an element generator: an element name, some attributes, and either no content, text or a broken close.</summary>
    /// <param name="names">The element names.</param>
    /// <param name="attributes">The attributes.</param>
    /// <returns>The generator.</returns>
    private static Gen<string> Element(string[] names, string[] attributes) =>
        Gen.Select(Gen.OneOf(names), Gen.OneOf(attributes).Array[0, ShapedWeight], Gen.OneOf(ElementEndings))
            .Select(static (name, chosen, ending) => $"<{name} {string.Join(' ', chosen)}{ending.Replace("{name}", name, StringComparison.Ordinal)}");
}
