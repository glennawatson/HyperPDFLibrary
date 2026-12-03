// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Composition;

/// <summary>The SVG properties an element has once its own and its ancestors' are combined.</summary>
[DebuggerDisplay("SvgStyle")]
internal sealed record SvgStyle
{
    /// <summary>The default font size in user units.</summary>
    private const float DefaultFontSize = 16F;

    /// <summary>The default miter limit.</summary>
    private const float DefaultMiterLimit = 4F;

    /// <summary>Gets the style of the root element before its own properties.</summary>
    internal static SvgStyle Initial { get; } = new();

    /// <summary>Gets the fill's text, resolved when a shape is drawn.</summary>
    internal string Fill { get; init; } = "black";

    /// <summary>Gets the stroke's text, resolved when a shape is drawn.</summary>
    internal string Stroke { get; init; } = "none";

    /// <summary>Gets the colour <c>currentColor</c> stands for.</summary>
    internal Vector3 CurrentColor { get; init; }

    /// <summary>Gets the stroke width in user units.</summary>
    internal float StrokeWidth { get; init; } = 1F;

    /// <summary>Gets the PDF line cap style.</summary>
    internal int Cap { get; init; }

    /// <summary>Gets the PDF line join style.</summary>
    internal int Join { get; init; }

    /// <summary>Gets the miter limit.</summary>
    internal float MiterLimit { get; init; } = DefaultMiterLimit;

    /// <summary>Gets the dash pattern, or empty for a solid line.</summary>
    internal float[] Dashes { get; init; } = [];

    /// <summary>Gets how far into the dash pattern a line starts.</summary>
    internal float DashOffset { get; init; }

    /// <summary>Gets a value indicating whether fills use the even-odd rule.</summary>
    internal bool EvenOdd { get; init; }

    /// <summary>Gets a value indicating whether clip paths use the even-odd rule.</summary>
    internal bool ClipEvenOdd { get; init; }

    /// <summary>Gets the fill's own opacity.</summary>
    internal float FillOpacity { get; init; } = 1F;

    /// <summary>Gets the stroke's own opacity.</summary>
    internal float StrokeOpacity { get; init; } = 1F;

    /// <summary>Gets the opacity of the groups the element is in, multiplied together.</summary>
    internal float GroupOpacity { get; init; } = 1F;

    /// <summary>Gets the font size in user units.</summary>
    internal float FontSize { get; init; } = DefaultFontSize;

    /// <summary>Gets the bundled typeface the font family maps to.</summary>
    internal PdfBundledFontFamily Family { get; init; }

    /// <summary>Gets a value indicating whether text is bold.</summary>
    internal bool Bold { get; init; }

    /// <summary>Gets a value indicating whether text is italic.</summary>
    internal bool Italic { get; init; }

    /// <summary>Gets where a text's position is along it: 0 start, 0.5 middle, 1 end.</summary>
    internal float Anchor { get; init; }

    /// <summary>Gets a value indicating whether the element is drawn; <c>display: none</c> and <c>visibility: hidden</c> turn it off.</summary>
    internal bool Visible { get; init; } = true;
}
