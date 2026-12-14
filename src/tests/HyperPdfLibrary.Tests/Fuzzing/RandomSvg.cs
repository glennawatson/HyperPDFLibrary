// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>
/// Writes well-formed SVG from a tape of choices: every element, paint, gradient, clip path, transform, path command and
/// presentation attribute the reader knows, along with values it does not know, which it reports as warnings.
/// </summary>
internal static partial class RandomSvg
{
    /// <summary>The deepest elements nest.</summary>
    private const int Depth = 2;

    /// <summary>The number of element makers that nest nothing.</summary>
    private const int LeafElements = 3;

    /// <summary>The gradients in the definitions.</summary>
    private const int Gradients = 4;

    /// <summary>The clip paths in the definitions.</summary>
    private const int ClipPaths = 2;

    /// <summary>The most shapes, children or transforms in a list.</summary>
    private const int MaximumItems = 3;

    /// <summary>The most presentation attributes of an element.</summary>
    private const int MaximumAttributes = 4;

    /// <summary>The attribute holding a transform.</summary>
    private const string Transform = "transform";

    /// <summary>The root lengths.</summary>
    private static readonly string[] RootLengths =
    [
        "100", "50%", "120pt", "3cm", "20mm", "2in", "4pc", "8em", "150px", "0", "-5", "wide", "10 %", "1e39", "3q", "3pz", "3cz", "3mz", "3iz", "3ez", "3px", "3xm", "3xc",
    ];

    /// <summary>The view boxes.</summary>
    private static readonly string[] ViewBoxes = ["0 0 100 100", "10 10 50 80", "0,0,200,50", "0 0 -1 10", "0 0 10", "junk", "0 0 100 0"];

    /// <summary>The aspect ratio settings.</summary>
    private static readonly string[] Ratios =
    [
        "none", "xMinYMin meet", "xMidYMid slice", "xMaxYMax", "xMinYMax slice", "xMaxYMin", "defer xMidYMid meet", "bogus", string.Empty,
    ];

    /// <summary>The titles.</summary>
    private static readonly string[] Titles = ["Picture", " ", "A title"];

    /// <summary>The elements that hold others.</summary>
    private static readonly string[] Containers = ["g", "a", "switch", "svg"];

    /// <summary>The elements the reader skips or does not know.</summary>
    private static readonly string[] OtherElements =
    [
        "<image href=\"a.png\"/>", "<metadata/>", "<foreignObject/>", "<style>rect{}</style>",

        // Names close to those of shapes, which are not shapes.
        "<pale/>", "<reck/>", "<circus/>", "<ellipsis/>", "<lime/>", "<polylime/>", "<polygun/>", "<patch/>", "<rest/>",
    ];

    /// <summary>What a use element may refer to.</summary>
    private static readonly string[] UseTargets = ["#s", "#r", "#g0", "#missing", "http://example.test/x.svg#a", "#c0"];

    /// <summary>Makes each kind of element, those that nest nothing first.</summary>
    private static readonly Action<Choices, StringBuilder, int>[] ElementMakers =
    [
        static (c, svg, _) => AppendShape(c, svg),
        static (c, svg, _) => AppendShape(c, svg),
        static (c, svg, _) => AppendText(c, svg),
        static (c, svg, _) => AppendUse(c, svg),
        static (c, svg, depth) => _ = svg.Append(c.Pick(OtherElements)),
        AppendContainer,
        AppendContainer,
    ];

    /// <summary>Makes a document.</summary>
    /// <param name="choices">The decisions.</param>
    /// <returns>The SVG text.</returns>
    internal static string Create(Choices choices)
    {
        var svg = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\"");
        AppendRootSettings(choices, svg);
        AppendPresentation(choices, svg);
        _ = svg.Append('>');
        if (choices.Flag())
        {
            _ = svg.Append("<title>").Append(choices.Pick(Titles)).Append("</title>");
        }

        _ = svg.Append("<desc>About it</desc>");
        AppendDefinitions(choices, svg);
        var count = choices.Between(1, MaximumItems + MaximumItems);
        for (var i = 0; i < count; i++)
        {
            AppendElement(choices, svg, 0);
        }

        return svg.Append("</svg>").ToString();
    }

    /// <summary>Appends the root's size, view box and aspect ratio.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    private static void AppendRootSettings(Choices choices, StringBuilder svg)
    {
        if (!choices.Uncommon())
        {
            Attribute(svg, "width", choices.Pick(RootLengths));
        }

        if (!choices.Uncommon())
        {
            Attribute(svg, "height", choices.Pick(RootLengths));
        }

        if (!choices.Uncommon())
        {
            Attribute(svg, "viewBox", choices.Pick(ViewBoxes));
        }

        if (choices.Uncommon())
        {
            Attribute(svg, "preserveAspectRatio", choices.Pick(Ratios));
        }
    }

    /// <summary>Appends an element.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    /// <param name="depth">How deeply it is nested.</param>
    private static void AppendElement(Choices choices, StringBuilder svg, int depth) =>
        ElementMakers[choices.Next(depth >= Depth ? LeafElements : ElementMakers.Length)](choices, svg, depth);

    /// <summary>Appends an element that holds others.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    /// <param name="depth">How deeply it is nested.</param>
    private static void AppendContainer(Choices choices, StringBuilder svg, int depth)
    {
        var name = choices.Pick(Containers);
        _ = svg.Append('<').Append(name);
        if (name == "svg" && choices.Flag())
        {
            Attribute(svg, "x", choices.Pick("5", "10%", "z"));
            Attribute(svg, "y", "5");
        }

        AppendPresentation(choices, svg);
        _ = svg.Append('>');
        var count = choices.Next(MaximumItems + 1);
        for (var i = 0; i < count; i++)
        {
            AppendElement(choices, svg, depth + 1);
        }

        _ = svg.Append("</").Append(name).Append('>');
    }

    /// <summary>Appends a use element.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    private static void AppendUse(Choices choices, StringBuilder svg)
    {
        _ = svg.Append("<use");
        if (!choices.Rare())
        {
            Attribute(svg, choices.Flag() ? "href" : "xlink:href", choices.Pick(UseTargets));
        }

        if (choices.Flag())
        {
            Attribute(svg, "x", choices.Pick("20", "25%"));
            Attribute(svg, "y", "10");
        }

        AppendPresentation(choices, svg);
        _ = svg.Append("/>");
    }

    /// <summary>Appends an attribute.</summary>
    /// <param name="svg">The text.</param>
    /// <param name="name">The name.</param>
    /// <param name="value">The value, which holds no ampersand or angle bracket.</param>
    private static void Attribute(StringBuilder svg, string name, string value) =>
        _ = svg.Append(' ').Append(name).Append("=\"").Append(value.Replace("\"", "&quot;", StringComparison.Ordinal)).Append('"');
}
