// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace HyperPdfLibrary.Composition;

/// <content>Resolves paints, gradients and clip paths.</content>
internal sealed partial class SvgParser
{
    /// <summary>The start of a paint or clip path that refers to something by URL.</summary>
    private const string UrlStart = "url(";

    /// <summary>The start of a reference to an element of the same SVG.</summary>
    private const string LocalUrlStart = "url(#";

    /// <summary>The most gradients one may inherit from through <c>href</c>.</summary>
    private const int MaximumGradientChain = 8;

    /// <summary>The default end of a linear gradient: 100% of the bounding box.</summary>
    private const string Whole = "100%";

    /// <summary>The default centre and radius of a radial gradient: 50% of the bounding box.</summary>
    private const string HalfWay = "50%";

    /// <summary>The index of a radial gradient's focus y in its coordinates.</summary>
    private const int FocusY = 4;

    /// <summary>The index of a radial gradient's focus x in its coordinates.</summary>
    private const int FocusX = 3;

    /// <summary>Gets an attribute from the first gradient of a chain that has it.</summary>
    /// <param name="chain">The chain.</param>
    /// <param name="name">The attribute.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    private static string? Inherited(List<XElement> chain, string name)
    {
        foreach (var element in chain)
        {
            if (element.Attribute(name)?.Value is { } value)
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>Reads one gradient coordinate.</summary>
    /// <param name="chain">The chain.</param>
    /// <param name="name">The attribute.</param>
    /// <param name="fallback">The value when no gradient of the chain has it.</param>
    /// <param name="boundingBox">Whether the value is a fraction of the bounding box.</param>
    /// <param name="reference">The length 100% is in user space.</param>
    /// <returns>The coordinate.</returns>
    private static float GradientLength(List<XElement> chain, string name, string fallback, bool boundingBox, float reference)
    {
        var text = Inherited(chain, name) ?? fallback;
        if (boundingBox)
        {
            return TryNumberOrPercent(text, out var fraction) ? fraction : 0F;
        }

        return SvgValues.TryReadLength(text, reference, SvgStyle.Initial.FontSize, out var value) ? value : 0F;
    }

    /// <summary>Resolves a fill or stroke.</summary>
    /// <param name="text">The paint, such as <c>none</c>, a colour or <c>url(#id) fallback</c>.</param>
    /// <param name="style">The style, for <c>currentColor</c>.</param>
    /// <returns>The paint.</returns>
    private SvgPaint ResolvePaint(string text, SvgStyle style)
    {
        var value = text.Trim();
        if (value is "none" or "transparent")
        {
            return SvgPaint.None;
        }

        if (value == "currentColor")
        {
            return new(SvgPaintKind.Color, style.CurrentColor, null);
        }

        if (value.StartsWith(UrlStart, StringComparison.Ordinal))
        {
            return ResolveUrlPaint(value, style);
        }

        if (SvgValues.TryReadColor(value, out var color))
        {
            return new(SvgPaintKind.Color, color, null);
        }

        Warn($"The paint '{value}' is not one this reader knows; black was used.");
        return SvgPaint.Black;
    }

    /// <summary>Resolves a paint that refers to a gradient, falling back to the colour after it.</summary>
    /// <param name="value">The paint, starting <c>url(</c>.</param>
    /// <param name="style">The style, for a fallback colour of <c>currentColor</c>.</param>
    /// <returns>The gradient, the fallback colour, or nothing.</returns>
    private SvgPaint ResolveUrlPaint(string value, SvgStyle style)
    {
        var close = value.IndexOf(')', StringComparison.Ordinal);
        var reference = close > 0 ? value[UrlStart.Length..close].Trim().Trim('\'', '"') : string.Empty;
        var fallback = close > 0 ? value[(close + 1)..].Trim() : string.Empty;
        if (reference.StartsWith('#') && GetGradient(reference[1..]) is { } gradient)
        {
            return gradient.Stops.Count == 1 ? new(SvgPaintKind.Color, gradient.Stops[0].Color, null) : new(SvgPaintKind.Gradient, default, gradient);
        }

        if (fallback.Length > 0)
        {
            return ResolvePaint(fallback, style);
        }

        Warn($"The paint '{value}' does not refer to a gradient of this SVG; nothing was painted.");
        return SvgPaint.None;
    }

    /// <summary>Gets a gradient by id, reading it the first time.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The gradient, or <see langword="null"/> when there is no such gradient or it has no stops.</returns>
    private SvgGradient? GetGradient(string id)
    {
        ref var gradient = ref CollectionsMarshal.GetValueRefOrAddDefault(_gradients, id, out var exists);
        if (!exists)
        {
            gradient = ReadGradient(id);
        }

        return gradient;
    }

    /// <summary>Reads a gradient, with what it inherits from the gradients its <c>href</c> chain names.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The gradient, or <see langword="null"/>.</returns>
    private SvgGradient? ReadGradient(string id)
    {
        var chain = CollectChain(id);
        if (chain.Count == 0)
        {
            return null;
        }

        var radial = chain[0].Name.LocalName == "radialGradient";
        var units = Inherited(chain, "gradientUnits") != "userSpaceOnUse";
        if (!SvgValues.TryReadTransform(Inherited(chain, "gradientTransform"), out var transform))
        {
            Warn("A gradient's transform could not be read.");
        }

        if (Inherited(chain, "spreadMethod") is "reflect" or "repeat")
        {
            Warn("Reflected and repeated gradients are drawn padded.");
        }

        var stops = ReadStops(chain);
        if (stops.Count == 0)
        {
            return null;
        }

        var coordinates = radial ? ReadRadial(chain, units) : ReadLinear(chain, units);
        return new(radial, coordinates, units, transform, stops);
    }

    /// <summary>Collects a gradient and the gradients it inherits from, nearest first.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The chain, empty when the id is not a gradient.</returns>
    private List<XElement> CollectChain(string id)
    {
        var chain = new List<XElement>();
        var next = id;
        while (next is not null && chain.Count < MaximumGradientChain && _ids.TryGetValue(next, out var element)
            && element.Name.LocalName is "linearGradient" or "radialGradient" && !chain.Contains(element))
        {
            chain.Add(element);
            var href = GetHref(element);
            next = href is not null && href.StartsWith('#') ? href[1..] : null;
        }

        return chain;
    }

    /// <summary>Reads the stops of the first gradient of a chain that has any.</summary>
    /// <param name="chain">The chain.</param>
    /// <returns>The stops, in order, each no earlier than the one before.</returns>
    private List<SvgStop> ReadStops(List<XElement> chain)
    {
        var stops = new List<SvgStop>();
        foreach (var element in chain)
        {
            var last = 0F;
            foreach (var stop in element.Elements())
            {
                if (stop.Name.LocalName == "stop")
                {
                    stops.Add(ReadStop(stop, ref last));
                }
            }

            if (stops.Count > 0)
            {
                break;
            }
        }

        return stops;
    }

    /// <summary>Reads one stop, which is never earlier than the stop before it.</summary>
    /// <param name="stop">The stop element.</param>
    /// <param name="last">The offset of the stop before; it becomes this stop's offset.</param>
    /// <returns>The stop.</returns>
    private SvgStop ReadStop(XElement stop, ref float last)
    {
        // Gradients that inherit the same stops each read them again.
        SpendOn(stop);
        var properties = ReadProperties(stop);
        var offset = properties.TryGetValue("offset", out var o) && TryNumberOrPercent(o, out var ov) ? Math.Clamp(ov, 0F, 1F) : 0F;
        last = MathF.Max(last, offset);
        var color = properties.TryGetValue("stop-color", out var c) && SvgValues.TryReadColor(c, out var cv) ? cv : Vector3.Zero;
        if (Opacity(properties, "stop-opacity") < 1F)
        {
            Warn("Gradient stop opacity is drawn opaque.");
        }

        return new(last, color);
    }

    /// <summary>Reads a linear gradient's x1, y1, x2 and y2.</summary>
    /// <param name="chain">The chain.</param>
    /// <param name="boundingBox">Whether the values are fractions of the bounding box.</param>
    /// <returns>The coordinates.</returns>
    private float[] ReadLinear(List<XElement> chain, bool boundingBox) =>
    [
        GradientLength(chain, "x1", "0", boundingBox, _viewWidth),
        GradientLength(chain, "y1", "0", boundingBox, _viewHeight),
        GradientLength(chain, "x2", Whole, boundingBox, _viewWidth),
        GradientLength(chain, "y2", "0", boundingBox, _viewHeight),
    ];

    /// <summary>Reads a radial gradient's cx, cy, r, fx and fy.</summary>
    /// <param name="chain">The chain.</param>
    /// <param name="boundingBox">Whether the values are fractions of the bounding box.</param>
    /// <returns>The coordinates.</returns>
    private float[] ReadRadial(List<XElement> chain, bool boundingBox)
    {
        var values = new float[FocusY + 1];
        values[0] = GradientLength(chain, "cx", HalfWay, boundingBox, _viewWidth);
        values[1] = GradientLength(chain, "cy", HalfWay, boundingBox, _viewHeight);

        // A negative radius is an error, and PDF cannot say one; none at all paints the last stop's colour.
        values[2] = MathF.Max(0F, GradientLength(chain, "r", HalfWay, boundingBox, Diagonal));
        values[FocusX] = Inherited(chain, "fx") is null ? values[0] : GradientLength(chain, "fx", HalfWay, boundingBox, _viewWidth);
        values[FocusY] = Inherited(chain, "fy") is null ? values[1] : GradientLength(chain, "fy", HalfWay, boundingBox, _viewHeight);
        return values;
    }

    /// <summary>Adds the clip path an element names to the clips that apply to it.</summary>
    /// <param name="element">The element.</param>
    /// <param name="userSpace">The transform from the element's user space to the root's, which the clip path is drawn in.</param>
    /// <param name="clips">The clips that apply to its parent.</param>
    /// <returns>The clips that apply to the element.</returns>
    private List<SvgClip> AddClip(XElement element, Matrix3x2 userSpace, List<SvgClip> clips)
    {
        var reference = ReadProperties(element).GetValueOrDefault("clip-path");
        if (reference is null or "none")
        {
            return clips;
        }

        var id = reference.StartsWith(LocalUrlStart, StringComparison.Ordinal) && reference.EndsWith(')') ? reference[LocalUrlStart.Length..^1].Trim('\'', '"') : null;
        if (id is null || !_ids.TryGetValue(id, out var clipPath) || clipPath.Name.LocalName != "clipPath")
        {
            Warn($"The clip path '{reference}' is not a clip path of this SVG; nothing was clipped.");
            return clips;
        }

        if (clipPath.Attribute("clipPathUnits")?.Value == "objectBoundingBox")
        {
            Warn("Clip paths in bounding box units are not supported; nothing was clipped.");
            return clips;
        }

        return [.. clips, BuildClip(clipPath, userSpace)];
    }

    /// <summary>Builds a clip path from its shapes, each moved into the root's user space.</summary>
    /// <param name="clipPath">The clip path element.</param>
    /// <param name="userSpace">The transform from the user space of the element it clips to the root's.</param>
    /// <returns>The clip.</returns>
    private SvgClip BuildClip(XElement clipPath, Matrix3x2 userSpace)
    {
        var all = new List<SvgSegment>();
        var evenOdd = false;
        SpendOn(clipPath);
        _ = SvgValues.TryReadTransform(clipPath.Attribute("transform")?.Value, out var own);
        foreach (var child in clipPath.Elements())
        {
            SpendOn(child);
            var shape = new List<SvgSegment>();
            if (!BuildShape(child, child.Name.LocalName, shape))
            {
                continue;
            }

            Spend(shape.Count);

            _ = SvgValues.TryReadTransform(child.Attribute("transform")?.Value, out var local);
            var matrix = local * own * userSpace;
            evenOdd |= ApplyStyle(SvgStyle.Initial, child).ClipEvenOdd;
            foreach (var segment in shape)
            {
                all.Add(new(segment.Kind, Vector2.Transform(segment.Control1, matrix), Vector2.Transform(segment.Control2, matrix), Vector2.Transform(segment.End, matrix)));
            }
        }

        return new(all, evenOdd);
    }
}
