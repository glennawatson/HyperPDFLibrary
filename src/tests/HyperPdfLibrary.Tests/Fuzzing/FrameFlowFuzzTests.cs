// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the space a positioned, floating or in-flow frame reserves on its page.</summary>
public sealed class FrameFlowFuzzTests
{
    /// <summary>A centred frame divides the remaining column width equally after the paragraph indent.</summary>
    [Test]
    public void CenteredFrameLeavesEqualGaps() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (left, indent, gap) =>
        {
            var width = 1 + gap + gap + indent;
            var section = new PdfSection([]);
            var env = new LayoutEnv(new(new(), [section]), DateTimeOffset.UnixEpoch, false);
            var page = new PagePlan(1, new(1, section), 1, 1);
            var cursor = new FlowCursor(env, page, new(width + left, 1, left, width, 1, 0), null);
            var frame = new PdfFrame([]) { Position = PdfFramePosition.Flow, Wrap = PdfFrameWrap.None, Alignment = PdfTextAlignment.Center, Width = 1, Height = 1 };
            var flow = new FrameFlow(env, frame, new(indent, null, null));
            return flow.Place(cursor) == PlaceResult.Finished && flow.PlacedBounds is { } box
                && MathF.Abs(box.X - (left + indent + gap)) < float.Epsilon && MathF.Abs(box.Right - (left + width - gap)) < float.Epsilon;
        });

    /// <summary>Only an in-flow frame can defer placement or exclude other content.</summary>
    [Test]
    public void PlacementDeterminesWhetherTextMoves() =>
        Gen.Select(Gen.Byte, Gen.Enum<PdfFramePosition>(), Gen.Enum<PdfFrameWrap>(), Gen.Enum<PdfTextAlignment>(), Gen.Bool).Sample(static (offset, position, wrap, align, sized) =>
        {
            const int Extent = 64;
            const int FrameWidth = 12;
            var section = new PdfSection([]);
            var env = new LayoutEnv(new(new(), [section]), DateTimeOffset.UnixEpoch, false);
            var page = new PagePlan(1, new(1, section), 1, 1);
            var cursor = new FlowCursor(env, page, new(Extent, Extent, 1, Extent - 1, Extent, 0), null) { Y = 0 };
            var frame = new PdfFrame([])
            {
                Position = position, Wrap = wrap, Alignment = align, Left = offset, Top = offset, Width = sized ? FrameWidth : null, Height = sized ? Extent : null,
                Padding = PdfInsets.Uniform(1), Borders = sized ? PdfBorders.Box(PdfBorderSide.Solid(1, PdfCanvasColor.Black)) : default,
                Shading = sized ? PdfCanvasColor.Black : null, SpaceAfter = 1, SpaceBefore = 1,
            };
            var flow = new FrameFlow(env, frame, new(1, null, null));
            var height = flow.MeasureStart(cursor);
            var inFlow = position == PdfFramePosition.Flow;
            if (inFlow && wrap != PdfFrameWrap.None && (flow.Place(cursor) != PlaceResult.NeedsPage || flow.PlacedBounds is not null))
            {
                return false;
            }

            cursor.Y = Extent;
            if (flow.Place(cursor) != PlaceResult.Finished || flow.PlacedBounds is not { } box)
            {
                return false;
            }

            var takesRoom = inFlow && wrap == PdfFrameWrap.TopAndBottom;
            var floats = inFlow && wrap is PdfFrameWrap.Left or PdfFrameWrap.Right;
            return MathF.Abs(height - (takesRoom ? box.Height : 0F)) < float.Epsilon && MathF.Abs(cursor.Y - (Extent - height)) < float.Epsilon
                && MathF.Abs(flow.SpaceBefore - (takesRoom ? 1 : 0)) < float.Epsilon && MathF.Abs(flow.SpaceAfter - flow.SpaceBefore) < float.Epsilon
                && page.Exclusions.Count == (floats ? 1 : 0) && page.Commands.OfType<FillCommand>().Any() == sized;
        });
}
