// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks repeated marginal text using page-relative geometry and independently varied page numbers.</summary>
public sealed class SemanticFurnitureFuzzTests
{
    /// <summary>The generated page width and height.</summary>
    private const int Side = 100;

    /// <summary>A number, letter case, or spaces can change between pages. Ordinary body text is not furniture.</summary>
    [Test]
    public void MarginalTextMatchesInAdjacentPages() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (number, footer, samePosition, tagged) =>
        {
            var top = footer ? Side - 1 : 0;
            var page = Page(top, $"{number}  PAGE {number}", tagged);
            var neighbour = Page(samePosition ? top : Side - 1 - top, $"1 Page {number + 1}", false);
            var found = SemanticFurniture.Find(page, neighbour, null);
            var node = page.Nodes[0];
            var expected = samePosition && !tagged;
            var hidden = new SemanticContext(new(), found);
            var shown = new SemanticContext(new() { IncludeArtifacts = true }, found);
            return found.Contains(node) == expected && SemanticFurniture.Find(page, null, neighbour).SetEquals(found)
                && hidden.Skips(node) == expected && !shown.Skips(node) && !found.Contains(page.Nodes[1]);
        });

    /// <summary>Makes a page with one marginal label and a paragraph in the middle.</summary>
    /// <param name="top">The y coordinate of the label.</param>
    /// <param name="text">What the label says.</param>
    /// <param name="tagged">Whether the reading order came from tags.</param>
    /// <returns>The semantic page.</returns>
    private static PdfSemanticPage Page(int top, string text, bool tagged)
    {
        var origin = tagged ? PdfNodeOrigin.Tagged : PdfNodeOrigin.Inferred;
        const int middle = Side / 2;
        var label = new PdfSemanticNode(PdfSemanticRole.Paragraph, origin, 0) { Text = text, Bounds = new(0, top, Side, top + 1) };
        var paragraph = new PdfSemanticNode(PdfSemanticRole.Paragraph, origin, 0) { Text = "body", Bounds = new(0, middle, Side, middle + 1) };
        var content = new PdfMarkedContentPage(0, string.Empty, [], McidGraphics.Empty, false, new([], [], Side, Side), default);
        return new(0, origin, [label, paragraph], content);
    }
}
