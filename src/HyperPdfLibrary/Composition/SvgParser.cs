// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Xml;
using System.Xml.Linq;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Reads a bounded subset of SVG into a scene: shapes, paths, groups, <c>use</c>, transforms, fills and strokes, linear and
/// radial gradients, clip paths, opacity and simple text. Anything else is skipped with a warning, and nothing outside the
/// text is ever fetched or run.
/// </summary>
[DebuggerDisplay("SvgParser: {_warnings.Count} warnings")]
internal sealed partial class SvgParser
{
    /// <summary>CSS pixels, SVG's user units, are three quarters of a point.</summary>
    internal const float PointsPerPixel = 0.75F;

    /// <summary>The width SVG gives a picture that names none.</summary>
    private const float DefaultWidth = 300F;

    /// <summary>The height SVG gives a picture that names none.</summary>
    private const float DefaultHeight = 150F;

    /// <summary>One half.</summary>
    private const float Half = 0.5F;

    /// <summary>The numbers of a point, and of the parts of a dash pattern that repeat.</summary>
    private const int Pair = 2;

    /// <summary>The numbers of a view box.</summary>
    private const int ViewBoxValues = 4;

    /// <summary>The index of the view box's height.</summary>
    private const int ViewBoxHeight = 3;

    /// <summary>The work a file may make for each character it may have, counting characters and segments.</summary>
    private const int WorkPerCharacter = 2;

    /// <summary>The limits.</summary>
    private readonly PdfSvgOptions _options;

    /// <summary>Receives a note for each thing that was skipped.</summary>
    private readonly List<string> _warnings;

    /// <summary>The warnings already given, so each is given once.</summary>
    private readonly HashSet<string> _warned = [with(StringComparer.Ordinal)];

    /// <summary>The elements with an id, by id.</summary>
    private readonly Dictionary<string, XElement> _ids = [with(StringComparer.Ordinal)];

    /// <summary>The gradients already resolved, by id.</summary>
    private readonly Dictionary<string, SvgGradient?> _gradients = [with(StringComparer.Ordinal)];

    /// <summary>What the scene draws, in painting order.</summary>
    private readonly List<SvgItem> _items = [];

    /// <summary>The path commands still allowed.</summary>
    private int _pathBudget;

    /// <summary>The elements that may still be drawn, counting each one a <c>use</c> draws again.</summary>
    private int _drawBudget;

    /// <summary>The work that may still be done, counting what each <c>use</c> and clip path reads again.</summary>
    private long _workBudget;

    /// <summary>The width of the root's view box in user units, which percentages of widths are of.</summary>
    private float _viewWidth = DefaultWidth;

    /// <summary>The height of the root's view box in user units, which percentages of heights are of.</summary>
    private float _viewHeight = DefaultHeight;

    /// <summary>Initializes a new instance of the <see cref="SvgParser"/> class.</summary>
    /// <param name="options">The limits.</param>
    /// <param name="warnings">Receives a note for each thing that was skipped.</param>
    private SvgParser(PdfSvgOptions options, List<string> warnings)
    {
        _options = options;
        _warnings = warnings;
        _pathBudget = options.MaximumPathCommands;
        _drawBudget = options.MaximumElements;

        // A file that draws nothing twice reads each character once and makes fewer segments than it has characters.
        _workBudget = (long)options.MaximumLength * WorkPerCharacter;
    }

    /// <summary>Gets the length percentages of a length that is neither a width nor a height are of.</summary>
    private float Diagonal => MathF.Sqrt(((_viewWidth * _viewWidth) + (_viewHeight * _viewHeight)) * Half);

    /// <summary>Reads an SVG document.</summary>
    /// <param name="svg">The SVG.</param>
    /// <param name="options">The limits.</param>
    /// <param name="warnings">Receives a note for each thing that was skipped.</param>
    /// <param name="title">The picture's title, or <see langword="null"/> when it has none.</param>
    /// <returns>The scene.</returns>
    /// <exception cref="FormatException">The text is not well formed SVG, has a document type declaration, or is over a limit.</exception>
    internal static SvgScene Parse(string svg, PdfSvgOptions options, List<string> warnings, out string? title)
    {
        var root = Load(svg, options);
        var parser = new SvgParser(options, warnings);
        parser.Index(root);
        title = FindTitle(root);
        var (width, height, view, clip) = parser.ReadViewport(root);
        parser.VisitChildren(root, parser.ApplyStyle(SvgStyle.Initial, root), Matrix3x2.Identity, [], 0);
        return new(width, height, view, clip, parser._items);
    }

    /// <summary>Loads the XML, refusing document type declarations, entities and anything outside it.</summary>
    /// <param name="svg">The SVG.</param>
    /// <param name="options">The limits.</param>
    /// <returns>The root element.</returns>
    /// <exception cref="FormatException">The text is not well formed, has a document type declaration, is over a limit or is not SVG.</exception>
    private static XElement Load(string svg, PdfSvgOptions options)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = options.MaximumLength,
            MaxCharactersFromEntities = 0,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
        };
        try
        {
            using var text = new StringReader(svg);
            using var reader = XmlReader.Create(text, settings);
            var root = XElement.Load(reader, LoadOptions.None);
            return root.Name.LocalName == "svg" ? root : throw new FormatException("The root element is not an svg element.");
        }
        catch (XmlException exception)
        {
            throw new FormatException($"The text is not well formed SVG: {exception.Message}", exception);
        }
    }

    /// <summary>Finds the picture's title: the text of the root's first <c>title</c> child.</summary>
    /// <param name="root">The root element.</param>
    /// <returns>The title, or <see langword="null"/>.</returns>
    private static string? FindTitle(XElement root)
    {
        foreach (var child in root.Elements())
        {
            if (child.Name.LocalName == "title" && !string.IsNullOrWhiteSpace(child.Value))
            {
                return child.Value.Trim();
            }
        }

        return null;
    }

    /// <summary>Counts the elements, checks the nesting and records every element's id.</summary>
    /// <param name="root">The root element.</param>
    /// <exception cref="FormatException">There are too many elements or they nest too deeply.</exception>
    private void Index(XElement root)
    {
        var count = 0;
        var stack = new Stack<(XElement Element, int Depth)>();
        stack.Push((root, 0));
        while (stack.TryPop(out var entry))
        {
            count++;
            if (count > _options.MaximumElements || entry.Depth > _options.MaximumDepth)
            {
                throw new FormatException("The SVG has more elements, or nests them more deeply, than the options allow.");
            }

            if (entry.Element.Attribute("id")?.Value is { Length: > 0 } id)
            {
                _ = _ids.TryAdd(id, entry.Element);
            }

            foreach (var child in entry.Element.Elements())
            {
                stack.Push((child, entry.Depth + 1));
            }
        }
    }

    /// <summary>Works out the picture's size in points and how its user space maps onto it.</summary>
    /// <param name="root">The root element.</param>
    /// <returns>The size, the transform from user space to the picture's box, and whether the view box is clipped.</returns>
    private (float Width, float Height, Matrix3x2 View, bool Clip) ReadViewport(XElement root)
    {
        var box = SvgValues.ReadNumberList(root.Attribute("viewBox")?.Value);
        var hasBox = box.Count == ViewBoxValues && box[2] > 0F && box[ViewBoxHeight] > 0F;
        var width = ReadRootLength(root, "width", hasBox ? box[2] : DefaultWidth);
        var height = ReadRootLength(root, "height", hasBox ? box[ViewBoxHeight] : DefaultHeight);
        _viewWidth = hasBox ? box[2] : width;
        _viewHeight = hasBox ? box[ViewBoxHeight] : height;
        var view = Matrix3x2.CreateScale(PointsPerPixel);
        var clip = false;
        if (hasBox)
        {
            view = SvgViewBox.Fit(root.Attribute("preserveAspectRatio")?.Value, new(box[0], box[1], _viewWidth, _viewHeight), new(width, height), out clip) * view;
        }

        return (width * PointsPerPixel, height * PointsPerPixel, view, clip);
    }

    /// <summary>Reads the root's width or height.</summary>
    /// <param name="root">The root element.</param>
    /// <param name="name">The attribute.</param>
    /// <param name="fallback">The length when it is missing or a percentage.</param>
    /// <returns>The length in user units.</returns>
    private float ReadRootLength(XElement root, string name, float fallback)
    {
        var text = root.Attribute(name)?.Value;
        if (text is null || text.TrimEnd().EndsWith('%'))
        {
            return fallback;
        }

        if (SvgValues.TryReadLength(text, fallback, SvgStyle.Initial.FontSize, out var value) && value > 0F)
        {
            return value;
        }

        Warn($"The root's {name} '{text}' is not a length; {fallback} was used.");
        return fallback;
    }

    /// <summary>Gives a warning once.</summary>
    /// <param name="message">The warning.</param>
    private void Warn(string message)
    {
        if (_warned.Add(message))
        {
            _warnings.Add(message);
        }
    }

    /// <summary>Takes the work of reading an element's attributes from the budget.</summary>
    /// <param name="element">The element about to be read.</param>
    /// <exception cref="FormatException">The file draws more than its limits allow.</exception>
    private void SpendOn(XElement element)
    {
        var work = 1L;
        foreach (var attribute in element.Attributes())
        {
            work += attribute.Value.Length;
        }

        Spend(work);
    }

    /// <summary>Takes the work of writing what an element is drawn with, which is written again for every element drawn.</summary>
    /// <param name="clips">The clips that apply to the element.</param>
    /// <param name="fill">The element's fill.</param>
    /// <param name="dashes">The dash pattern of its stroke.</param>
    /// <exception cref="FormatException">The file draws more than its limits allow.</exception>
    private void SpendOnDrawing(List<SvgClip> clips, in SvgPaint fill, float[] dashes)
    {
        var work = (long)dashes.Length + (fill.Gradient?.Stops.Count ?? 0);
        foreach (var clip in clips)
        {
            work += clip.Segments.Count;
        }

        Spend(work);
    }

    /// <summary>
    /// Takes work from the budget. A <c>use</c> element or a clip path draws the same content again, so a file of a few
    /// hundred characters can otherwise ask for any amount of drawing.
    /// </summary>
    /// <param name="work">The characters read or segments made.</param>
    /// <exception cref="FormatException">The file draws more than its limits allow.</exception>
    private void Spend(long work)
    {
        _workBudget -= work;
        if (_workBudget >= 0 && _drawBudget >= 0)
        {
            return;
        }

        throw new FormatException("The SVG draws more, through its use elements and clip paths, than the options allow.");
    }
}
