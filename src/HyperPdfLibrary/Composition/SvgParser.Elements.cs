// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text;
using System.Xml.Linq;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Composition;

/// <content>Walks the elements and turns shapes and text into scene items.</content>
internal sealed partial class SvgParser
{
    /// <summary>The share of a circle's radius a cubic curve's control arm is, for a quarter of the circle.</summary>
    private const float Kappa = 0.5522848F;

    /// <summary>The elements that hold nothing drawn directly.</summary>
    private static readonly HashSet<string> Silent = [with(StringComparer.Ordinal), "defs", "title", "desc", "metadata", "linearGradient", "radialGradient", "clipPath", "symbol", "stop"];

    /// <summary>Builds a rectangle with rounded corners.</summary>
    /// <param name="corner">The top left corner.</param>
    /// <param name="size">The width and height.</param>
    /// <param name="radii">The corner radii.</param>
    /// <param name="segments">Receives the path.</param>
    private static void AddRoundedRect(Vector2 corner, Vector2 size, Vector2 radii, List<SvgSegment> segments)
    {
        var (x, y, w, h, rx, ry) = (corner.X, corner.Y, size.X, size.Y, radii.X, radii.Y);
        var kx = rx * Kappa;
        var ky = ry * Kappa;
        segments.Add(new(SvgSegmentKind.Move, default, default, new(x + rx, y)));
        segments.Add(new(SvgSegmentKind.Line, default, default, new(x + w - rx, y)));
        segments.Add(new(SvgSegmentKind.Cubic, new(x + w - rx + kx, y), new(x + w, y + ry - ky), new(x + w, y + ry)));
        segments.Add(new(SvgSegmentKind.Line, default, default, new(x + w, y + h - ry)));
        segments.Add(new(SvgSegmentKind.Cubic, new(x + w, y + h - ry + ky), new(x + w - rx + kx, y + h), new(x + w - rx, y + h)));
        segments.Add(new(SvgSegmentKind.Line, default, default, new(x + rx, y + h)));
        segments.Add(new(SvgSegmentKind.Cubic, new(x + rx - kx, y + h), new(x, y + h - ry + ky), new(x, y + h - ry)));
        segments.Add(new(SvgSegmentKind.Line, default, default, new(x, y + ry)));
        segments.Add(new(SvgSegmentKind.Cubic, new(x, y + ry - ky), new(x + rx - kx, y), new(x + rx, y)));
        segments.Add(new(SvgSegmentKind.Close, default, default, new(x + rx, y)));
    }

    /// <summary>Builds a run of straight lines through points.</summary>
    /// <param name="numbers">The x and y of each point.</param>
    /// <param name="close">Whether the run closes back to its start.</param>
    /// <param name="segments">Receives the path.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    private static bool AddPoints(List<float> numbers, bool close, List<SvgSegment> segments)
    {
        for (var i = 0; i + 1 < numbers.Count; i += Pair)
        {
            segments.Add(new(i == 0 ? SvgSegmentKind.Move : SvgSegmentKind.Line, default, default, new(numbers[i], numbers[i + 1])));
        }

        if (close && segments.Count > 0)
        {
            segments.Add(new(SvgSegmentKind.Close, default, default, segments[0].End));
        }

        return true;
    }

    /// <summary>Reads the first number of a list attribute such as a text's x.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <returns>The number, or 0.</returns>
    private static float FirstNumber(XElement element, string name)
    {
        var numbers = SvgValues.ReadNumberList(element.Attribute(name)?.Value);
        return numbers.Count > 0 ? numbers[0] : 0F;
    }

    /// <summary>Gets an element's <c>href</c> or <c>xlink:href</c>.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The reference, or <see langword="null"/>.</returns>
    private static string? GetHref(XElement element)
    {
        foreach (var attribute in element.Attributes())
        {
            if (attribute.Name.LocalName == "href")
            {
                return attribute.Value.Trim();
            }
        }

        return null;
    }

    /// <summary>Visits the children of an element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="style">The element's style.</param>
    /// <param name="transform">The transform from the element's user space to the root's.</param>
    /// <param name="clips">The clips that apply.</param>
    /// <param name="depth">How deep the element is, counting <c>use</c> references.</param>
    private void VisitChildren(XElement element, SvgStyle style, Matrix3x2 transform, List<SvgClip> clips, int depth)
    {
        foreach (var child in element.Elements())
        {
            Visit(child, style, transform, clips, depth + 1);
        }
    }

    /// <summary>Visits one element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="parentStyle">The parent's style.</param>
    /// <param name="parentTransform">The transform from the parent's user space to the root's.</param>
    /// <param name="parentClips">The clips that apply to the parent.</param>
    /// <param name="depth">How deep the element is.</param>
    private void Visit(XElement element, SvgStyle parentStyle, Matrix3x2 parentTransform, List<SvgClip> parentClips, int depth)
    {
        var name = element.Name.LocalName;
        if (Silent.Contains(name) || depth > _options.MaximumDepth)
        {
            return;
        }

        _drawBudget--;
        SpendOn(element);
        var style = ApplyStyle(parentStyle, element);
        if (!style.Visible)
        {
            return;
        }

        WarnUnsupportedAttributes(element);
        var transformText = element.Attribute("transform")?.Value;
        if (!SvgValues.TryReadTransform(transformText, out var local))
        {
            Warn($"A transform '{transformText}' could not be read; the parts after the error were skipped.");
        }

        var transform = local * parentTransform;
        var clips = AddClip(element, transform, parentClips);
        VisitKind(element, name, style, transform, clips, depth);
    }

    /// <summary>Draws an element by its kind.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">Its local name.</param>
    /// <param name="style">Its style.</param>
    /// <param name="transform">The transform from its user space to the root's.</param>
    /// <param name="clips">The clips that apply.</param>
    /// <param name="depth">How deep it is.</param>
    private void VisitKind(XElement element, string name, SvgStyle style, Matrix3x2 transform, List<SvgClip> clips, int depth)
    {
        if (name is "g" or "a" or "switch")
        {
            VisitChildren(element, style, transform, clips, depth);
            return;
        }

        if (name == "svg")
        {
            VisitChildren(element, style, Matrix3x2.CreateTranslation(Length(element, "x", _viewWidth), Length(element, "y", _viewHeight)) * transform, clips, depth);
            return;
        }

        if (name == "use")
        {
            VisitUse(element, style, transform, clips, depth);
            return;
        }

        if (name == "text")
        {
            AddText(element, style, transform, clips);
            return;
        }

        AddShape(element, name, style, transform, clips);
    }

    /// <summary>Draws the element a <c>use</c> refers to, moved by the use's x and y.</summary>
    /// <param name="element">The use element.</param>
    /// <param name="style">Its style, which the referenced element inherits.</param>
    /// <param name="transform">The transform from its user space to the root's.</param>
    /// <param name="clips">The clips that apply.</param>
    /// <param name="depth">How deep it is.</param>
    private void VisitUse(XElement element, SvgStyle style, Matrix3x2 transform, List<SvgClip> clips, int depth)
    {
        var href = GetHref(element);
        if (href is null || !href.StartsWith('#'))
        {
            Warn($"A use element refers to '{href}', which is not an element of this SVG; outside references are never fetched.");
            return;
        }

        if (!_ids.TryGetValue(href[1..], out var target))
        {
            Warn($"A use element refers to '{href}', which this SVG does not have.");
            return;
        }

        var moved = Matrix3x2.CreateTranslation(Length(element, "x", _viewWidth), Length(element, "y", _viewHeight)) * transform;
        if (target.Name.LocalName == "symbol")
        {
            SpendOn(target);
            VisitChildren(target, ApplyStyle(style, target), moved, clips, depth + 1);
            return;
        }

        Visit(target, style, moved, clips, depth + 1);
    }

    /// <summary>Adds a shape element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">Its local name.</param>
    /// <param name="style">Its style.</param>
    /// <param name="transform">The transform from its user space to the root's.</param>
    /// <param name="clips">The clips that apply.</param>
    private void AddShape(XElement element, string name, SvgStyle style, Matrix3x2 transform, List<SvgClip> clips)
    {
        var segments = new List<SvgSegment>();
        if (!BuildShape(element, name, segments))
        {
            return;
        }

        Spend(segments.Count);

        var fill = ResolvePaint(style.Fill, style);
        var stroke = ResolvePaint(style.Stroke, style);
        if (segments.Count == 0 || (fill.Kind == SvgPaintKind.None && stroke.Kind == SvgPaintKind.None))
        {
            return;
        }

        SpendOnDrawing(clips, fill, style.Dashes);
        var outline = new SvgStroke(style.StrokeWidth, style.Cap, style.Join, style.MiterLimit, style.Dashes, style.DashOffset);
        var opacity = style.GroupOpacity;
        _items.Add(new SvgShape(transform, clips, style.FillOpacity * opacity, style.StrokeOpacity * opacity, segments, fill, style.EvenOdd, stroke, outline));
    }

    /// <summary>Builds the path of a shape element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">Its local name.</param>
    /// <param name="segments">Receives the path.</param>
    /// <returns><see langword="false"/> when the element is not a shape this reader draws.</returns>
    private bool BuildShape(XElement element, string name, List<SvgSegment> segments)
    {
        var known = name switch
        {
            "path" => ReadPath(element, segments),
            "rect" => AddRect(element, segments),
            "circle" or "ellipse" => AddEllipse(element, name == "circle", segments),
            "line" => AddPoints([Length(element, "x1", _viewWidth), Length(element, "y1", _viewHeight), Length(element, "x2", _viewWidth), Length(element, "y2", _viewHeight)], false, segments),
            "polyline" or "polygon" => AddPoints(SvgValues.ReadNumberList(element.Attribute("points")?.Value), name == "polygon", segments),
            _ => false,
        };
        if (!known)
        {
            Warn($"The {name} element is not supported and was skipped.");
        }

        return known;
    }

    /// <summary>Reads a path element's data.</summary>
    /// <param name="element">The element.</param>
    /// <param name="segments">Receives the path.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    private bool ReadPath(XElement element, List<SvgSegment> segments)
    {
        if (!SvgPathData.Read(element.Attribute("d")?.Value ?? string.Empty, segments, ref _pathBudget))
        {
            Warn("A path's data has an error or is over the limit; it was drawn up to that point.");
        }

        return true;
    }

    /// <summary>Builds a rectangle, with rounded corners when it has radii.</summary>
    /// <param name="element">The element.</param>
    /// <param name="segments">Receives the path.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    private bool AddRect(XElement element, List<SvgSegment> segments)
    {
        var x = Length(element, "x", _viewWidth);
        var y = Length(element, "y", _viewHeight);
        var w = Length(element, "width", _viewWidth);
        var h = Length(element, "height", _viewHeight);
        if (w <= 0F || h <= 0F)
        {
            return true;
        }

        var hasRx = element.Attribute("rx") is not null;
        var hasRy = element.Attribute("ry") is not null;
        var rx = hasRx ? Length(element, "rx", _viewWidth) : Length(element, "ry", _viewHeight);
        var ry = hasRy ? Length(element, "ry", _viewHeight) : rx;
        rx = Math.Clamp(rx, 0F, w * Half);
        ry = Math.Clamp(ry, 0F, h * Half);
        if (rx <= 0F || ry <= 0F)
        {
            return AddPoints([x, y, x + w, y, x + w, y + h, x, y + h], true, segments);
        }

        AddRoundedRect(new(x, y), new(w, h), new(rx, ry), segments);
        return true;
    }

    /// <summary>Builds a circle or ellipse from four cubic curves.</summary>
    /// <param name="element">The element.</param>
    /// <param name="circle">Whether it is a circle, with one radius.</param>
    /// <param name="segments">Receives the path.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    private bool AddEllipse(XElement element, bool circle, List<SvgSegment> segments)
    {
        var center = new Vector2(Length(element, "cx", _viewWidth), Length(element, "cy", _viewHeight));
        var rx = circle ? Length(element, "r", Diagonal) : Length(element, "rx", _viewWidth);
        var ry = circle ? rx : Length(element, "ry", _viewHeight);
        if (rx <= 0F || ry <= 0F)
        {
            return true;
        }

        var k = new Vector2(rx * Kappa, ry * Kappa);
        var (cx, cy) = (center.X, center.Y);
        segments.Add(new(SvgSegmentKind.Move, default, default, new(cx + rx, cy)));
        segments.Add(new(SvgSegmentKind.Cubic, new(cx + rx, cy + k.Y), new(cx + k.X, cy + ry), new(cx, cy + ry)));
        segments.Add(new(SvgSegmentKind.Cubic, new(cx - k.X, cy + ry), new(cx - rx, cy + k.Y), new(cx - rx, cy)));
        segments.Add(new(SvgSegmentKind.Cubic, new(cx - rx, cy - k.Y), new(cx - k.X, cy - ry), new(cx, cy - ry)));
        segments.Add(new(SvgSegmentKind.Cubic, new(cx + k.X, cy - ry), new(cx + rx, cy - k.Y), new(cx + rx, cy)));
        segments.Add(new(SvgSegmentKind.Close, default, default, new(cx + rx, cy)));
        return true;
    }

    /// <summary>Adds a text element as one line of text: its own text and that of its <c>tspan</c> children, at its first x and y.</summary>
    /// <param name="element">The element.</param>
    /// <param name="style">Its style.</param>
    /// <param name="transform">The transform from its user space to the root's.</param>
    /// <param name="clips">The clips that apply.</param>
    private void AddText(XElement element, SvgStyle style, Matrix3x2 transform, List<SvgClip> clips)
    {
        var text = new StringBuilder();
        foreach (var node in element.DescendantNodes())
        {
            if (node is XText part)
            {
                _ = text.Append(part.Value);
            }
        }

        Spend(text.Length);
        var content = string.Join(' ', text.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var fill = ResolvePaint(style.Fill, style);
        if (content.Length == 0 || fill.Kind == SvgPaintKind.None)
        {
            return;
        }

        var color = fill.Kind == SvgPaintKind.Color ? fill.Color : Required.Value(fill.Gradient).Stops[0].Color;
        var position = new Vector2(FirstNumber(element, "x"), FirstNumber(element, "y"));
        var opacity = style.FillOpacity * style.GroupOpacity;
        SpendOnDrawing(clips, fill, []);
        _items.Add(new SvgText(transform, clips, opacity, opacity, content, position, style.FontSize, style.Family, style.Bold, style.Italic, style.Anchor, color));
    }

    /// <summary>Reads a length attribute.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The attribute.</param>
    /// <param name="reference">The length 100% is.</param>
    /// <returns>The length in user units, or 0 when it is missing or not a length.</returns>
    private float Length(XElement element, string name, float reference)
    {
        var text = element.Attribute(name)?.Value;
        if (text is null)
        {
            return 0F;
        }

        if (SvgValues.TryReadLength(text, reference, SvgStyle.Initial.FontSize, out var value))
        {
            return value;
        }

        Warn($"The {name} '{text}' is not a length this reader knows; 0 was used.");
        return 0F;
    }

    /// <summary>Warns about attributes that ask for effects this reader does not draw.</summary>
    /// <param name="element">The element.</param>
    private void WarnUnsupportedAttributes(XElement element)
    {
        foreach (var attribute in element.Attributes())
        {
            var name = attribute.Name.LocalName;
            if (name is "filter" or "mask" or "marker-start" or "marker-mid" or "marker-end" || name.StartsWith("on", StringComparison.Ordinal))
            {
                Warn($"The {name} attribute is not supported and was ignored.");
            }
        }
    }
}
