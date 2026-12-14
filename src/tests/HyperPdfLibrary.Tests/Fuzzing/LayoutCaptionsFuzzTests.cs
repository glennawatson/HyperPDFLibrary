// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks figure and table captions inferred from neighbouring text.</summary>
public sealed class LayoutCaptionsFuzzTests
{
    /// <summary>The length limit for a caption paragraph.</summary>
    private const int Limit = 400;

    /// <summary>The word must introduce a number and the entire paragraph must fit the limit.</summary>
    [Test]
    public void NumberedCaptionWordsAcceptOneOptionalPeriod() =>
        Gen.Select(
            Gen.OneOf("FIG", "Table", "diagram", "EXHIBIT"),
            Gen.OneOf(string.Empty, ".", ". ", "  ", "..", "x"),
            Gen.OneOf(string.Empty, "1", "a"),
            Gen.Bool).Sample(static (word, separator, number, longText) =>
        {
            var text = word + separator + number + (longText ? new string('x', Limit) : string.Empty);
            return LayoutCaptions.IsCaption(text) == (!longText && number == "1" && separator is not (".." or "x"));
        });

    /// <summary>Near, overlapping caption paragraphs attach to their neighbour; other nodes keep their position.</summary>
    [Test]
    public void CaptionsRequireOverlapAndProximity() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (above, near, overlapping, paragraph) =>
        {
            const int side = 20;
            const int far = 8;
            var gap = near ? 1 : far;
            var y = above ? -gap - 1 : side + gap;
            var x = overlapping ? 0 : side;
            var caption = new PdfSemanticNode(paragraph ? PdfSemanticRole.Paragraph : PdfSemanticRole.Heading, PdfNodeOrigin.Inferred, 0)
                { Text = "Figure 1", Bounds = new(x, y, x + side, y + 1) };
            var figure = new PdfSemanticNode(PdfSemanticRole.Figure, PdfNodeOrigin.Inferred, 0) { Bounds = new(0, 0, side, side) };
            List<PdfSemanticNode> nodes = above ? [caption, figure] : [figure, caption];
            LayoutCaptions.Link(nodes, 1);
            var attaches = near && overlapping && paragraph;
            return nodes.Contains(caption) != attaches && figure.Children.Count == (attaches ? 1 : 0);
        });
}
