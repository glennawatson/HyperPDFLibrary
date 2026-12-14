// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the vertical space a horizontal rule consumes and its behaviour at a page boundary.</summary>
public sealed class RuleFlowFuzzTests
{
    /// <summary>A rule at the top is placed even if taller than the entire page, so layout always makes progress.</summary>
    [Test]
    public void RuleConsumesExactlyItsThickness() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (length, atTop) =>
        {
            const float PageHeight = 100;
            var rule = new RuleFlow(new() { Thickness = length + 1, SpaceBefore = length, SpaceAfter = 1 }, 1);
            var section = new PdfSection([]);
            var page = new PagePlan(1, new(1, section), 1, 1);
            var env = new LayoutEnv(new(new(), [section]), DateTimeOffset.UnixEpoch, false);
            var cursor = new FlowCursor(env, page, new(PageHeight, PageHeight, 0, PageHeight, PageHeight, 0), null) { Y = atTop ? PageHeight : 0 };
            var height = rule.MeasureStart(cursor);
            var placed = rule.Place(cursor);
            return atTop
                ? placed == PlaceResult.Finished && page.Commands.Single() is StrokeCommand && MathF.Abs(cursor.Y - (PageHeight - height)) < float.Epsilon
                    && MathF.Abs(rule.SpaceBefore - length) < float.Epsilon && MathF.Abs(rule.SpaceAfter - 1) < float.Epsilon
                : placed == PlaceResult.NeedsPage && page.Commands.Count == 0;
        });
}
