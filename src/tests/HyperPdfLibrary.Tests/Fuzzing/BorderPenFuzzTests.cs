// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how grid and paragraph borders translate to drawing pens.</summary>
public sealed class BorderPenFuzzTests
{
    /// <summary>The dash pattern scales with the requested width, and choosing only horizontal edges leaves the vertical edges unset.</summary>
    [Test]
    public void StrokesKeepTheirWidthsAndEdgeSelection() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Enum<PdfLineStyle>()).Sample(static (width, gray, style) =>
        {
            const int Gap = 2;
            const int Dash = 3;
            var color = PdfCanvasColor.Gray((float)gray / byte.MaxValue);
            var side = PdfBorderSide.Solid(width, color) with { Style = style };
            var pen = BorderPen.Create(side);
            var horizontal = PdfBorders.TopAndBottom(side);
            var box = PdfBorders.Box(side);
            var pattern = style switch
            {
                PdfLineStyle.Dotted => pen.Dash.Span.SequenceEqual([width, width * Gap]) && pen.Cap == PdfLineCap.Round,
                PdfLineStyle.Dashed => pen.Dash.Span.SequenceEqual([width * Dash, width * Gap]),
                _ => pen.Dash.IsEmpty,
            };
            return pattern && pen.Color == color && MathF.Abs(pen.Width - width) < float.Epsilon && PdfBorders.None.IsEmpty && !box.IsEmpty
                && box == new PdfBorders(side, side, side, side) && horizontal == new PdfBorders(null, side, null, side);
        });
}
