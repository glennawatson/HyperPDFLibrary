// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how a line of text is inset beside overlapping and touching floating frames.</summary>
public sealed class CursorBoundsFuzzTests
{
    /// <summary>Only a positive overlap counts, and multiple exclusions on each side use the largest inset rather than their sum.</summary>
    [Test]
    public void TouchingFramesDoNotIndentALine() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (left, right) =>
        {
            const float Top = 40;
            const float Bottom = 20;
            var page = new PagePlan(1, new(1, new([])), 1, 1);
            page.Exclusions.Add(new(Top, Bottom, left, 0));
            page.Exclusions.Add(new(Top, Bottom, 0, right));
            page.Exclusions.Add(new(Top, Bottom, left, right));
            var bounds = new CursorBounds(page);
            return bounds.GetSpan(Top + 1, 1) == LineSpan.None && bounds.GetSpan(Bottom, 1) == LineSpan.None && bounds.GetSpan(Top, 1) == new LineSpan(left, right);
        });
}
