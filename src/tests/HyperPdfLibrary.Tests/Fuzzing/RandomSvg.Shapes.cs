// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>The shapes and text of a generated SVG.</summary>
internal static partial class RandomSvg
{
    /// <summary>The most commands appended to a path's start.</summary>
    private const int MaximumCommands = 9;

    /// <summary>The rectangle widths.</summary>
    private static readonly string[] Widths = ["30", "0", "50%", "x"];

    /// <summary>The rectangle heights.</summary>
    private static readonly string[] Heights = ["20", "-2"];

    /// <summary>The corner radii.</summary>
    private static readonly string[] Radii = ["4", "100", "0", "-1", "3"];

    /// <summary>The point lists.</summary>
    private static readonly string[] Points = ["0,0 10,0 10,10", "1 1 2", string.Empty, "0 0 5 9 junk 3 3", "0 0 9 9"];

    /// <summary>Makes each kind of shape.</summary>
    private static readonly Action<Choices, StringBuilder>[] ShapeMakers =
    [
        AppendPath,
        AppendRect,
        static (c, svg) =>
        {
            _ = svg.Append("<circle cx=\"20\" cy=\"20\"");
            Attribute(svg, "r", c.Pick("10", "0", "10%"));
        },
        static (c, svg) =>
        {
            _ = svg.Append("<ellipse");
            Attribute(svg, "rx", c.Pick("10", "0"));
            Attribute(svg, "ry", c.Pick("5", "-1"));
        },
        static (c, svg) =>
        {
            _ = svg.Append("<line x1=\"0\"");
            Attribute(svg, "y2", c.Pick("40", "q"));
        },
        static (c, svg) =>
        {
            _ = svg.Append(c.Flag() ? "<polygon" : "<polyline");
            if (!c.Rare())
            {
                Attribute(svg, "points", c.Pick(Points));
            }
        },
    ];

    /// <summary>The ways path data starts, mostly with a move.</summary>
    private static readonly string[] PathStarts = ["M10 10", "m5,5", "M0 0 20 20", "L1 1", "Z", "M", "1 2", "x", "H4", "V4"];

    /// <summary>Path commands, complete and broken.</summary>
    private static readonly string[] Commands =
    [
        "L20 30", "l5-5 3 3", "H40", "h-3", "V12", "v4", "C1 2 3 4 5 6", "c1,1 2,2 3,3", "S8 8 9 9", "s1 1 2 2", "Q4 4 8 0",
        "q2 2 4 0", "T10 10", "t2 2", "A5 5 30 0 1 20 20", "a10 4 0 1 0 5 5", "a1 1 0 11 30 0", "a0 5 0 0 0 3 3", "a5 5 0 0 0 0 0",
        "A100 80 -45 1 1 -30 -30", "a200 1 90 1 1 1 1", "A1 1 0 0 0 100 0", "Z", "z", "3 4", "M1 1", "m2 2 3 3", "X5", "L", "H",
        "V", "C1 2", "S1", "Q1", "T", "A5 5 0 2 0 1 1", "A5", "A5 5", "A5 5 0", "A5 5 0 1", "A5 5 0 1 1", "1e2 .5", ",,", "M", "c1",
        "a5 5 0 0 1 1e-20 0", "a1e-30 1e-30 0 0 1 1e-30 0", "N 1 1", "E", "#",
    ];

    /// <summary>Text content.</summary>
    private static readonly string[] TextContents = ["Hello", "  ", "Two <tspan>parts</tspan> here", "&#x2603; snow", string.Empty];

    /// <summary>Text attributes and their values.</summary>
    private static readonly (string Name, string[] Values)[] TextAttributes =
    [
        ("text-anchor", ["middle", "end", "start", "inherit"]),
        ("font-size", ["12", "2em", "150%", "-1", "big"]),
        ("font-weight", ["bold", "bolder", "700", "400", "light"]),
        ("font-style", ["italic", "oblique", "normal"]),
        ("font-family", ["monospace", "Courier New", "sans-serif", "Times", "serif", "Fancy"]),
        ("x", ["10", "10 20", string.Empty]),
        ("y", ["30", "5"]),
    ];

    /// <summary>Appends a shape.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    private static void AppendShape(Choices choices, StringBuilder svg)
    {
        ShapeMakers[choices.Next(ShapeMakers.Length)](choices, svg);
        AppendPresentation(choices, svg);
        _ = svg.Append("/>");
    }

    /// <summary>Appends the start of a rectangle.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    private static void AppendRect(Choices choices, StringBuilder svg)
    {
        _ = svg.Append("<rect");
        Attribute(svg, "width", choices.Pick(Widths));
        Attribute(svg, "height", choices.Pick(Heights));
        if (choices.Flag())
        {
            Attribute(svg, "rx", choices.Pick(Radii));
        }

        if (choices.Flag())
        {
            Attribute(svg, "ry", choices.Pick(Radii));
        }
    }

    /// <summary>Appends the start of a path.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    private static void AppendPath(Choices choices, StringBuilder svg)
    {
        _ = svg.Append("<path");
        if (choices.Rare())
        {
            return;
        }

        var data = new StringBuilder(choices.Pick(PathStarts));
        var count = choices.Next(MaximumCommands);
        for (var i = 0; i < count; i++)
        {
            _ = data.Append(' ').Append(choices.Pick(Commands));
        }

        Attribute(svg, "d", data.ToString());
    }

    /// <summary>Appends text.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    private static void AppendText(Choices choices, StringBuilder svg)
    {
        _ = svg.Append("<text");
        foreach (var (name, values) in TextAttributes)
        {
            if (choices.Uncommon())
            {
                Attribute(svg, name, choices.Pick(values));
            }
        }

        AppendPresentation(choices, svg);
        _ = svg.Append('>').Append(choices.Pick(TextContents)).Append("</text>");
    }
}
