// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>The definitions of a generated SVG: gradients, clip paths, a symbol and a shape.</summary>
internal static partial class RandomSvg
{
    /// <summary>What a gradient may inherit from.</summary>
    private static readonly string[] GradientTargets = ["#g0", "#g1", "#g2", "#g3", "#r", "#nothing", "other.svg#g"];

    /// <summary>The gradient coordinate attributes.</summary>
    private static readonly string[] Coordinates = ["x1", "y1", "x2", "y2", "cx", "cy", "r", "fx", "fy"];

    /// <summary>The gradient coordinate values.</summary>
    private static readonly string[] CoordinateValues = ["10%", "0.5", "40", "-1", "bad"];

    /// <summary>The stop offsets.</summary>
    private static readonly string[] Offsets = ["0", "50%", "1", "0.2", "2", "-1", "x"];

    /// <summary>The stop colours.</summary>
    private static readonly string[] StopColors = ["red", "#00f", "rgb(0,128,0)", "nocolor"];

    /// <summary>The stop counts.</summary>
    private static readonly int[] StopCounts = [2, 0, 1, 3];

    /// <summary>The spread methods.</summary>
    private static readonly string[] SpreadMethods = ["reflect", "repeat", "pad"];

    /// <summary>Appends gradients, clip paths, a symbol and a shape that other elements refer to.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    private static void AppendDefinitions(Choices choices, StringBuilder svg)
    {
        _ = svg.Append("<defs>");
        for (var i = 0; i < Gradients; i++)
        {
            if (!choices.Uncommon())
            {
                AppendGradient(choices, svg, i);
            }
        }

        for (var i = 0; i < ClipPaths; i++)
        {
            AppendClipPath(choices, svg, i);
        }

        _ = svg.Append("<symbol id=\"s\"");
        AppendPresentation(choices, svg);
        _ = svg.Append('>');
        AppendShape(choices, svg);
        _ = svg.Append("</symbol><rect id=\"r\" width=\"10\" height=\"10\"/></defs>");
    }

    /// <summary>Appends a clip path.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    /// <param name="index">The clip path's number.</param>
    private static void AppendClipPath(Choices choices, StringBuilder svg, int index)
    {
        _ = svg.Append("<clipPath id=\"c").Append(index).Append('"');
        if (choices.Rare())
        {
            Attribute(svg, "clipPathUnits", choices.Pick("objectBoundingBox", "userSpaceOnUse"));
        }

        if (choices.Uncommon())
        {
            Attribute(svg, Transform, MakeTransform(choices));
        }

        _ = svg.Append('>');
        var count = choices.Next(MaximumItems);
        for (var j = 0; j < count; j++)
        {
            AppendShape(choices, svg);
        }

        _ = svg.Append("</clipPath>");
    }

    /// <summary>Appends a gradient, sometimes inheriting from another.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    /// <param name="index">The gradient's number.</param>
    private static void AppendGradient(Choices choices, StringBuilder svg, int index)
    {
        var kind = choices.Flag() ? "linearGradient" : "radialGradient";
        _ = svg.Append('<').Append(kind).Append(" id=\"g").Append(index).Append('"');
        AppendGradientSettings(choices, svg);
        _ = svg.Append('>');
        var stops = choices.Pick(StopCounts);
        for (var i = 0; i < stops; i++)
        {
            AppendStop(choices, svg);
        }

        if (choices.Rare())
        {
            _ = svg.Append("<desc>not a stop</desc>");
        }

        _ = svg.Append("</").Append(kind).Append('>');
    }

    /// <summary>Appends a gradient's link, units, transform, spread and coordinates.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    private static void AppendGradientSettings(Choices choices, StringBuilder svg)
    {
        if (choices.Uncommon())
        {
            Attribute(svg, choices.Flag() ? "href" : "xlink:href", choices.Pick(GradientTargets));
        }

        if (choices.Uncommon())
        {
            Attribute(svg, "gradientUnits", choices.Pick("userSpaceOnUse", "objectBoundingBox"));
        }

        if (choices.Uncommon())
        {
            Attribute(svg, "gradientTransform", MakeTransform(choices));
        }

        if (choices.Rare())
        {
            Attribute(svg, "spreadMethod", choices.Pick(SpreadMethods));
        }

        foreach (var name in Coordinates)
        {
            if (choices.Rare())
            {
                Attribute(svg, name, choices.Pick(CoordinateValues));
            }
        }
    }

    /// <summary>Appends a gradient stop.</summary>
    /// <param name="choices">The decisions.</param>
    /// <param name="svg">The text.</param>
    private static void AppendStop(Choices choices, StringBuilder svg)
    {
        _ = svg.Append("<stop");
        if (!choices.Rare())
        {
            Attribute(svg, "offset", choices.Pick(Offsets));
        }

        if (!choices.Rare())
        {
            Attribute(svg, "stop-color", choices.Pick(StopColors));
        }

        if (choices.Rare())
        {
            Attribute(svg, choices.Flag() ? "stop-opacity" : "style", choices.Pick("0.5", "1", "stop-opacity:0.2"));
        }

        _ = svg.Append("/>");
    }
}
