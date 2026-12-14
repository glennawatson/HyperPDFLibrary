// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks interleaving of a parent's glyphs with child text and link labels.</summary>
public sealed class SemanticInlineFuzzTests
{
    /// <summary>The last of three neighbouring glyphs.</summary>
    private const int Last = 2;

    /// <summary>A child's own range chooses where its link goes, even if the parent's glyph indexes arrive unsorted.</summary>
    [Test]
    public void InterleavesOwnGlyphsWithLinkText() =>
        Gen.Select(Gen.Char['A', 'Z'], Gen.Bool, Gen.Bool).Sample(static (letter, punctuation, suppress) =>
        {
            var text = $"A{letter}{(punctuation ? '!' : letter)}";
            PdfMarkedGlyph[] glyphs = [new(default, 0, false, 0, 1, 1), new(default, 0, false, 1, 1, 1), new(default, 0, false, Last, 1, 1)];
            var content = new PdfMarkedContentPage(0, text, glyphs, McidGraphics.Empty, false, new([], [], 1, 1), default);
            var parent = new PdfSemanticNode(PdfSemanticRole.Paragraph, PdfNodeOrigin.Tagged, 0);
            var link = new PdfSemanticNode(PdfSemanticRole.Link, PdfNodeOrigin.Tagged, 0) { LinkUri = "relative" };
            parent.SetGlyphs(content, [Last, 0]);
            link.SetGlyphs(content, [1]);
            parent.Add(link);
            if (suppress)
            {
                parent.ActualText = string.Empty;
            }

            var parts = SemanticInline.Read(parent);
            if (suppress)
            {
                return parts.Single().Text.Length == 0 && parts[0].Uri is null;
            }

            var expected = punctuation ? $"A {letter}!" : $"A {letter} {letter}";
            return SemanticInline.PlainText(parent) == expected && parts.Single(static part => part.Uri is not null).Text == letter.ToString();
        });

    /// <summary>Relative paths may contain a colon after their first slash. Only explicit supported schemes make absolute links.</summary>
    [Test]
    public void DistinguishesRelativePathsFromAbsoluteSchemes() =>
        Gen.Char['a', 'z'].Sample(static name =>
            SemanticInline.IsSafe($"path/{name}:section") && SemanticInline.IsSafe($"hTtPs://{name}.test") && SemanticInline.IsSafe($"#{name}")
            && !SemanticInline.IsSafe($" //{name}.test") && !SemanticInline.IsSafe($"{name}:unknown"));
}
