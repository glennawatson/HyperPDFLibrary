// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Composition;

/// <summary>A line of SVG text, drawn in one of the bundled typefaces.</summary>
/// <param name="Transform">The transform from the text's user space to the root's user space.</param>
/// <param name="Clips">The clip paths that apply.</param>
/// <param name="FillOpacity">The text's opacity.</param>
/// <param name="StrokeOpacity">Not used for text.</param>
/// <param name="Text">The text.</param>
/// <param name="Position">Where the baseline starts.</param>
/// <param name="Size">The font size in user units.</param>
/// <param name="Family">The bundled typeface.</param>
/// <param name="Bold">Whether the text is bold.</param>
/// <param name="Italic">Whether the text is italic.</param>
/// <param name="Anchor">Where the position is along the text: 0 start, 0.5 middle, 1 end.</param>
/// <param name="Color">The fill colour.</param>
[DebuggerDisplay("SvgText: {Text}")]
internal sealed record SvgText(
    Matrix3x2 Transform,
    List<SvgClip> Clips,
    float FillOpacity,
    float StrokeOpacity,
    string Text,
    Vector2 Position,
    float Size,
    PdfBundledFontFamily Family,
    bool Bold,
    bool Italic,
    float Anchor,
    Vector3 Color) : SvgItem(Transform, Clips, FillOpacity, StrokeOpacity);
