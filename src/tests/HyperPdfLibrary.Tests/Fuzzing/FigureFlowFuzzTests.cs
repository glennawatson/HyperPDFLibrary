// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the image box, structure node and page break chosen by figure layout.</summary>
public sealed class FigureFlowFuzzTests
{
    /// <summary>A figure that fits a fresh page but not the remaining space is deferred without drawing anything.</summary>
    [Test]
    public void PositionAndMeasureAgreeWithDrawnBox() =>
        Gen.Select(Gen.OneOf(Gen.Const((byte)0), Gen.Byte), Gen.Enum<PdfTextAlignment>(), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (value, alignment, tagged, sized, described) =>
        {
            const float Extent = 100;
            const float Indent = 5;
            const float Requested = 40;
            const float Half = 0.5F;
            const float Tolerance = 0.001F;
            var section = new PdfSection([]);
            var env = new LayoutEnv(new(new(), [section]), DateTimeOffset.UnixEpoch, tagged);
            var page = new PagePlan(1, new(1, section), 1, 1);
            var cursor = new FlowCursor(env, page, new(Extent, Extent, 0, Extent, Extent, 0), null);
            var spec = new FigureSpec(
                sized ? Requested : null,
                described ? Requested : null,
                value,
                value,
                alignment,
                0,
                1,
                described ? "Figure" : null,
                static (box, node, artifact) => new FillCommand(node, artifact, box, PdfCanvasColor.Black));
            var figure = new FigureFlow(env, spec, Indent, null);
            var height = figure.MeasureStart(cursor);
            cursor.Y = 0;
            if (figure.Place(cursor) != PlaceResult.NeedsPage || page.Commands.Count != 0)
            {
                return false;
            }

            cursor.Y = Extent;
            if (figure.Place(cursor) != PlaceResult.Finished || page.Commands.Single() is not FillCommand fill)
            {
                return false;
            }

            var room = Extent - Indent - fill.Box.Width;
            var offset = alignment switch { PdfTextAlignment.Right => room, PdfTextAlignment.Center => room * Half, _ => 0F };
            return (fill.Node is not null) == (tagged && described) && MathF.Abs(fill.Box.Height - height) < Tolerance && MathF.Abs(cursor.Y - fill.Box.Y) < Tolerance
                && MathF.Abs(fill.Box.X - (Indent + offset)) < Tolerance && figure.SpaceBefore < float.Epsilon && MathF.Abs(figure.SpaceAfter - 1) < float.Epsilon;
        });
}
