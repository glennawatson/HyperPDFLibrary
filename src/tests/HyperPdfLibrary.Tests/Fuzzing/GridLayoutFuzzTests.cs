// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the row group boundaries and painted rectangles of a grid with a spanning cell.</summary>
public sealed class GridLayoutFuzzTests
{
    /// <summary>A two-row cell stays together and receives exactly its group's height.</summary>
    [Test]
    public void SpanningCellsHaveOneUnbrokenBackground() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.OneOf(PdfVerticalAlignment.Top, PdfVerticalAlignment.Middle, PdfVerticalAlignment.Bottom)).Sample(static (space, lines, vertical) =>
        {
            const int Span = 2;
            const int Rows = 3;
            var width = space + 1;
            var cell = new PdfGridCell([]);
            var span = cell with { RowSpan = Span, Padding = PdfInsets.Uniform(width), Shading = PdfCanvasColor.Black, VerticalAlignment = vertical };
            var plain = cell with { Borders = PdfBorders.None };
            var grid = new PdfGrid([], [new([span, plain]), new([cell]), new([plain])])
            {
                HeaderRows = 1,
                Lines = lines ? PdfBorderSide.Solid(1, PdfCanvasColor.Black) : null,
                CellPadding = PdfInsets.None,
            };
            var env = new LayoutEnv(new(new(), []), DateTimeOffset.UnixEpoch, false);
            var layout = GridLayout.Build(env, grid, [width, width], Rows, null, PdfArtifactKind.Layout);
            var group = layout.Groups[0];
            var commands = new List<DrawCommand>();
            GridPainter.Draw(commands, layout, group, space, group.Height, PdfArtifactKind.Layout);
            var box = commands.OfType<FillCommand>().Single().Box;
            var next = new List<DrawCommand>();
            GridPainter.Draw(next, layout, layout.Groups[1], 0, 0, PdfArtifactKind.Layout);
            return group.Start == 0 && group.End == Span && layout.Groups[1].End == Rows && layout.Groups.Count == Span
                && group.Height >= layout.Cells[0].NeededHeight && MathF.Abs(layout.Width - (Span * width)) < float.Epsilon
                && box == new PdfCanvasBox(space, 0, width, group.Height) && !next.OfType<FillCommand>().Any();
        });
}
