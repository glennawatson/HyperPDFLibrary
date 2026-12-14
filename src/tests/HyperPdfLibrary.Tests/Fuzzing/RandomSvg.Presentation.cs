// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>The presentation attributes, paints and transforms of a generated SVG.</summary>
internal static partial class RandomSvg
{
    /// <summary>The attribute holding style declarations.</summary>
    private const string StyleAttribute = "style";

    /// <summary>The presentation attributes and their values.</summary>
    private static readonly (string Name, string[] Values)[] Presentation =
    [
        ("fill", Paints()),
        ("stroke", Paints()),
        ("opacity", ["0.5", "0", "1", "40%", "2", "clear"]),
        ("fill-opacity", ["0.5", "0", "1", "40%", "2", "clear"]),
        ("stroke-opacity", ["0.5", "0", "1", "40%", "2", "clear"]),
        ("fill-rule", ["evenodd", "nonzero"]),
        ("clip-rule", ["evenodd", "nonzero"]),
        ("display", ["none", "inline"]),
        ("visibility", ["hidden", "collapse", "visible"]),
        ("stroke-width", ["2", "0", "-1", "1em", "thick"]),
        ("stroke-miterlimit", ["4", "0.5", "x"]),
        ("stroke-dashoffset", ["2", "50%", "y"]),
        ("stroke-dasharray", ["4 2", "3", "none", "0 0", "-1 2", "1,2,3"]),
        ("stroke-linecap", ["round", "square", "butt", "other"]),
        ("stroke-linejoin", ["round", "bevel", "miter", "other"]),
        ("color", ["teal", "#123456", "none"]),
        ("clip-path", ["url(#c0)", "url(#c1)", "url('#c0')", "url(#missing)", "url(#r)", "none", "circle(5)", "url(#c0"]),
        (Transform, []),
        ("filter", ["x"]),
        ("mask", ["x"]),
        ("marker-end", ["x"]),
        ("onclick", ["x"]),
    ];

    /// <summary>The ways a style attribute may end.</summary>
    private static readonly string[] StyleEndings = [string.Empty, "nocolon;", ":novalue;", ";;"];

    /// <summary>Transforms, good and broken.</summary>
    private static readonly string[] Transforms =
    [
        "translate(3 4)", "translate(5)", "scale(2)", "scale(1 -1)", "rotate(30)", "rotate(45 10 10)", "skewX(10)", "skewY(-10)",
        "matrix(1 0 0 1 2 3)", "matrix(1,0,0)", "translate(1 2 3)", "rotate()", "spin(4)", "scale(a)", "matrix(1 2 3 4 5 6 7)",
        "translate", ")(", "scale(2) trailing",
    ];

    /// <summary>Gets the paint values.</summary>
    /// <returns>The paints.</returns>
    private static string[] Paints() =>
    [
        "red", "none", "transparent", "currentColor", "#abc", "#A0B0C0", "#12", "#ggg", "rgb(10,20,30)", "rgb(10%,20%,30%)", "rgb(1,2)",
        "rgb(a,b,c)", "navy", "notacolor", "url(#g0)", "url(#g1)", "url(#g2)", "url(\"#g3\")", "url(#missing)", "url(#missing) blue",
        "url(#r) none", "url(http://example.test/g)", "url(#g0",
    ];

    /// <summary>Appends presentation attributes, directly or in a style attribute.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    private static void AppendPresentation(Choices choices, StringBuilder svg)
    {
        var count = choices.Next(MaximumAttributes);
        var style = new StringBuilder();
        var used = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < count; i++)
        {
            var (name, values) = Presentation[choices.Next(Presentation.Length)];
            if (used.Add(name))
            {
                AppendProperty(choices, svg, style, name, name == Transform ? MakeTransform(choices) : choices.Pick(values));
            }
        }

        if (style.Length > 0 || choices.Rare())
        {
            Attribute(svg, StyleAttribute, style.Append(choices.Pick(StyleEndings)).ToString());
        }
    }

    /// <summary>Appends a property as an attribute or as a style declaration.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    /// <param name="style">The style declarations.</param>
    /// <param name="name">The property.</param>
    /// <param name="value">Its value.</param>
    private static void AppendProperty(Choices choices, StringBuilder svg, StringBuilder style, string name, string value)
    {
        if (name != Transform && choices.Uncommon())
        {
            _ = style.Append(name).Append(':').Append(value).Append(choices.Rare() ? " !important;" : ";");
            return;
        }

        Attribute(svg, name, value);
    }

    /// <summary>Makes a transform list, sometimes broken.</summary>
    /// <param name="choices">The decisions.</param>
    /// <returns>The transform.</returns>
    private static string MakeTransform(Choices choices)
    {
        var parts = new string[choices.Between(1, MaximumItems)];
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = choices.Pick(Transforms);
        }

        return string.Join(choices.Flag() ? " " : ",", parts);
    }
}
