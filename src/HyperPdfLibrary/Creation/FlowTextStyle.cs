// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>How a flowed paragraph or heading is drawn.</summary>
/// <param name="Font">The font.</param>
/// <param name="Size">The font size in points.</param>
/// <param name="Type">The structure type.</param>
/// <param name="Color">The text colour.</param>
/// <param name="Alignment">How lines align within the page margins.</param>
/// <param name="Background">The colour that fills each line between the margins, or <see langword="null"/> for none.</param>
/// <param name="Badge">The badge drawn after the last line, or <see langword="null"/> for none.</param>
[DebuggerDisplay("FlowTextStyle: {Type} {Size} pt")]
internal readonly record struct FlowTextStyle(
    PdfCanvasFont Font,
    float Size,
    string Type,
    PdfRgbColor Color,
    PdfTableAlignment Alignment,
    PdfRgbColor? Background,
    HeadingBadge? Badge);
