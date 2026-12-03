// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Xml.Linq;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Composition;

/// <content>Reads presentation attributes and the <c>style</c> attribute into an element's style.</content>
internal sealed partial class SvgParser
{
    /// <summary>The weight from which text is bold.</summary>
    private const int BoldWeight = 600;

    /// <summary>The PDF line cap style for square caps.</summary>
    private const int SquareCap = 2;

    /// <summary>The PDF line join style for bevelled joins.</summary>
    private const int BevelJoin = 2;

    /// <summary>The parts in a whole for a percentage.</summary>
    private const float Hundred = 100F;

    /// <summary>The share of the way along text that the middle anchor is.</summary>
    private const float MiddleAnchor = 0.5F;

    /// <summary>Reads an element's presentation attributes, then its <c>style</c> declarations, which win.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The properties by name.</returns>
    private static Dictionary<string, string> ReadProperties(XElement element)
    {
        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var attribute in element.Attributes())
        {
            if (attribute.Name.NamespaceName.Length == 0)
            {
                properties[attribute.Name.LocalName] = attribute.Value.Trim();
            }
        }

        if (!properties.TryGetValue("style", out var declarations))
        {
            return properties;
        }

        foreach (var declaration in declarations.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = declaration.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                properties[declaration[..colon].Trim()] = declaration[(colon + 1)..].Replace("!important", string.Empty, StringComparison.Ordinal).Trim();
            }
        }

        return properties;
    }

    /// <summary>Reads a dash pattern; an odd count of lengths repeats, as SVG asks.</summary>
    /// <param name="text">The pattern.</param>
    /// <returns>The lengths, or empty for a solid line.</returns>
    private static float[] ReadDashes(string text)
    {
        var lengths = text == "none" ? [] : SvgValues.ReadNumberList(text);
        var total = 0F;
        foreach (var length in lengths)
        {
            if (length < 0F)
            {
                return [];
            }

            total += length;
        }

        if (total <= 0F)
        {
            return [];
        }

        return lengths.Count % Pair == 0 ? [.. lengths] : [.. lengths, .. lengths];
    }

    /// <summary>Reads an opacity from 0 to 1.</summary>
    /// <param name="properties">The properties.</param>
    /// <param name="name">The property.</param>
    /// <returns>The opacity, or 1 when it is missing.</returns>
    private static float Opacity(Dictionary<string, string> properties, string name) =>
        properties.TryGetValue(name, out var text) && TryNumberOrPercent(text, out var value) ? Math.Clamp(value, 0F, 1F) : 1F;

    /// <summary>Reads a number or a percentage as a fraction.</summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The number.</param>
    /// <returns><see langword="false"/> when the text is not a number.</returns>
    private static bool TryNumberOrPercent(string text, out float value)
    {
        var percent = text.EndsWith('%');
        var ok = float.TryParse(percent ? text[..^1] : text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        value = percent ? value / Hundred : value;
        return ok && float.IsFinite(value);
    }

    /// <summary>Applies the fill, colour, visibility and opacity properties.</summary>
    /// <param name="style">The style so far.</param>
    /// <param name="properties">The properties.</param>
    /// <returns>The style.</returns>
    private static SvgStyle ApplyPaint(SvgStyle style, Dictionary<string, string> properties) => style with
    {
        CurrentColor = properties.TryGetValue("color", out var color) && SvgValues.TryReadColor(color, out var current) ? current : style.CurrentColor,
        Fill = properties.GetValueOrDefault("fill", style.Fill),
        Stroke = properties.GetValueOrDefault("stroke", style.Stroke),
        FillOpacity = properties.ContainsKey("fill-opacity") ? Opacity(properties, "fill-opacity") : style.FillOpacity,
        StrokeOpacity = properties.ContainsKey("stroke-opacity") ? Opacity(properties, "stroke-opacity") : style.StrokeOpacity,
        EvenOdd = IsEvenOdd(properties, "fill-rule", style.EvenOdd),
        ClipEvenOdd = IsEvenOdd(properties, "clip-rule", style.ClipEvenOdd),
        Visible = style.Visible && !IsHidden(properties),
    };

    /// <summary>Reads a fill or clip rule.</summary>
    /// <param name="properties">The properties.</param>
    /// <param name="name">The rule's property.</param>
    /// <param name="inherited">The rule the parent has.</param>
    /// <returns><see langword="true"/> for the even-odd rule.</returns>
    private static bool IsEvenOdd(Dictionary<string, string> properties, string name, bool inherited) =>
        properties.TryGetValue(name, out var rule) ? rule == "evenodd" : inherited;

    /// <summary>Determines whether an element turns itself off with <c>display</c> or <c>visibility</c>.</summary>
    /// <param name="properties">The properties.</param>
    /// <returns><see langword="true"/> when it is not drawn.</returns>
    private static bool IsHidden(Dictionary<string, string> properties) =>
        properties.GetValueOrDefault("display") == "none" || properties.GetValueOrDefault("visibility") is "hidden" or "collapse";

    /// <summary>Applies the font and text properties.</summary>
    /// <param name="style">The style so far.</param>
    /// <param name="properties">The properties.</param>
    /// <returns>The style.</returns>
    private static SvgStyle ApplyText(SvgStyle style, Dictionary<string, string> properties)
    {
        var size = properties.TryGetValue("font-size", out var s) && SvgValues.TryReadLength(s, style.FontSize, style.FontSize, out var sv) && sv > 0F ? sv : style.FontSize;
        var bold = IsBold(properties.GetValueOrDefault("font-weight"), style.Bold);
        var fontStyle = properties.GetValueOrDefault("font-style");
        return style with
        {
            FontSize = size,
            Bold = bold,
            Italic = fontStyle is null ? style.Italic : fontStyle is "italic" or "oblique",
            Family = properties.TryGetValue("font-family", out var family) ? MapFamily(family) : style.Family,
            Anchor = properties.GetValueOrDefault("text-anchor") switch
            {
                "middle" => MiddleAnchor,
                "end" => 1F,
                "start" => 0F,
                _ => style.Anchor,
            },
        };
    }

    /// <summary>Reads a font weight.</summary>
    /// <param name="weight">The weight, or <see langword="null"/> when the element has none.</param>
    /// <param name="inherited">Whether the parent's text is bold.</param>
    /// <returns>Whether the text is bold.</returns>
    private static bool IsBold(string? weight, bool inherited) => weight switch
    {
        null => inherited,
        "bold" or "bolder" => true,
        _ => int.TryParse(weight, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && number >= BoldWeight,
    };

    /// <summary>Maps a CSS font family list onto a bundled typeface.</summary>
    /// <param name="family">The list.</param>
    /// <returns>Serif for serif families, the fixed typeface for monospace ones, and sans otherwise.</returns>
    private static PdfBundledFontFamily MapFamily(string family)
    {
        var lower = family.ToLowerInvariant();
        if (lower.Contains("mono", StringComparison.Ordinal) || lower.Contains("courier", StringComparison.Ordinal))
        {
            return PdfBundledFontFamily.Fixed;
        }

        return lower.Contains("sans", StringComparison.Ordinal) || !(lower.Contains("serif", StringComparison.Ordinal) || lower.Contains("times", StringComparison.Ordinal))
            ? PdfBundledFontFamily.Sans
            : PdfBundledFontFamily.Serif;
    }

    /// <summary>Combines an element's properties with its parent's style.</summary>
    /// <param name="parent">The parent's style.</param>
    /// <param name="element">The element.</param>
    /// <returns>The element's style.</returns>
    private SvgStyle ApplyStyle(SvgStyle parent, XElement element)
    {
        var properties = ReadProperties(element);
        var style = parent with { GroupOpacity = parent.GroupOpacity * Opacity(properties, "opacity") };
        style = ApplyPaint(style, properties);
        style = ApplyStroke(style, properties);
        return ApplyText(style, properties);
    }

    /// <summary>Applies the stroke properties.</summary>
    /// <param name="style">The style so far.</param>
    /// <param name="properties">The properties.</param>
    /// <returns>The style.</returns>
    private SvgStyle ApplyStroke(SvgStyle style, Dictionary<string, string> properties)
    {
        var width = properties.TryGetValue("stroke-width", out var w) && SvgValues.TryReadLength(w, Diagonal, style.FontSize, out var wv) ? wv : style.StrokeWidth;
        var miter = properties.TryGetValue("stroke-miterlimit", out var m) && TryNumberOrPercent(m, out var mv) ? mv : style.MiterLimit;
        var offset = properties.TryGetValue("stroke-dashoffset", out var o) && SvgValues.TryReadLength(o, Diagonal, style.FontSize, out var ov) ? ov : style.DashOffset;
        return style with
        {
            StrokeWidth = MathF.Max(0F, width),
            MiterLimit = MathF.Max(1F, miter),
            DashOffset = offset,
            Dashes = properties.TryGetValue("stroke-dasharray", out var dashes) ? ReadDashes(dashes) : style.Dashes,
            Cap = properties.GetValueOrDefault("stroke-linecap") switch
            {
                "round" => 1,
                "square" => SquareCap,
                "butt" => 0,
                _ => style.Cap,
            },
            Join = properties.GetValueOrDefault("stroke-linejoin") switch
            {
                "round" => 1,
                "bevel" => BevelJoin,
                "miter" => 0,
                _ => style.Join,
            },
        };
    }
}
