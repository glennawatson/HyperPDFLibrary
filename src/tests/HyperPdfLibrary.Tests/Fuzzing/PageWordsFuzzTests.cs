// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TextLayer;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks word overlap against each edge of a native glyph.</summary>
public sealed class PageWordsFuzzTests
{
    /// <summary>Only words whose boxes contain the glyph centre are duplicates.</summary>
    [Test]
    public void WordsOutsideEachEdgeAreKept() => Gen.Int[1, FuzzInputs.MaximumTokens].Sample(static position =>
    {
        var point = new PdfViewerRect(position, position, position, position);
        var page = new PdfMarkedContentPage(0, "X", [new(point, -1, false, 0, 1, 1)], McidGraphics.Empty, false, new([], [], position + 1, position + 1), default);
        var words = new PageWords(page, 1);
        var region = new PdfOcrRegion(0, new(0, 0, position + 1, position + 1), 1, position + 1, position + 1, default);
        words.Add(
            region,
            [
                new("hit", point, 1),
                new("right", point with { Left = position + 1, Right = position + 1 }, 1),
                new("left", point with { Left = position - 1, Right = position - 1 }, 1),
                new("below", point with { Top = position + 1, Bottom = position + 1 }, 1),
                new("above", point with { Top = position - 1, Bottom = position - 1 }, 1),
            ]);
        return words.Duplicates.Single().Text == "hit" && words.Kept.Select(static word => word.Text).SequenceEqual(["right", "left", "below", "above"]);
    });
}
