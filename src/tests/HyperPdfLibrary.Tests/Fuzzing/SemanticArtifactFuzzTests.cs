// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the text and geometry of inferred and explicit page furniture.</summary>
public sealed class SemanticArtifactFuzzTests
{
    /// <summary>Font size, larger than the gap between adjacent letters.</summary>
    private const int Size = 8;

    /// <summary>Only glyphs on the same artifact line join. A large horizontal gap adds a space.</summary>
    [Test]
    public void LineBreaksAndWordGapsUseGlyphGeometry() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (x, newLine, gap, explicitNode) =>
        {
            var first = new PdfViewerRect(x, 0, x + 1, 1);
            var nextX = x + (gap ? Size : 1);
            var y = newLine ? Size : 0;
            var second = new PdfViewerRect(nextX, y, nextX + 1, y + 1);
            PdfMarkedGlyph[] glyphs = [new(first, -1, true, 0, 1, Size), new(second, -1, true, 1, 1, Size)];
            var content = new PdfMarkedContentPage(0, "AB", glyphs, McidGraphics.Empty, false, new([], [], Size, Size), default);
            var artifact = new PdfSemanticNode(PdfSemanticRole.Artifact, PdfNodeOrigin.Inferred, 0) { Text = "explicit", Bounds = first };
            var page = new PdfSemanticPage(0, PdfNodeOrigin.Inferred, [], content) { Artifacts = explicitNode ? [artifact] : [] };
            var lines = SemanticArtifact.Read(page);
            if (explicitNode)
            {
                return lines.Single() == new SemanticArtifact("explicit", first);
            }

            return newLine
                ? lines.SequenceEqual([new("A", first), new("B", second)])
                : lines.Single() == new SemanticArtifact(gap ? "A B" : "AB", new(first.Left, 0, second.Right, 1));
        });
}
