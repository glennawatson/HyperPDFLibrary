// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>A line of page furniture, such as a running header or a page number.</summary>
/// <param name="Text">The text.</param>
/// <param name="Bounds">Where it is on the page.</param>
[DebuggerDisplay("SemanticArtifact: {Text}")]
internal readonly record struct SemanticArtifact(string Text, PdfViewerRect Bounds)
{
    /// <summary>The share of the font size a gap between glyphs must reach to read as a space.</summary>
    private const float SpaceShare = 0.25F;

    /// <summary>The share of the font size two glyphs' tops may differ by and still be on one line.</summary>
    private const float LineShare = 0.5F;

    /// <summary>
    /// Reads a page's furniture: its artifact nodes when the layout was inferred, else the lines of glyphs a tagged page marks
    /// as artifacts.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>The lines.</returns>
    internal static List<SemanticArtifact> Read(PdfSemanticPage page)
    {
        var lines = new List<SemanticArtifact>();
        if (page.Artifacts.Count > 0)
        {
            foreach (var artifact in page.Artifacts)
            {
                lines.Add(new(SemanticInline.PlainText(artifact), artifact.Bounds));
            }

            return lines;
        }

        if (page.Content is { } content)
        {
            ReadGlyphs(content, lines);
        }

        return lines;
    }

    /// <summary>Gathers the artifact glyphs into lines, breaking where another glyph comes between or the line changes.</summary>
    /// <param name="content">The page's glyphs.</param>
    /// <param name="lines">Receives the lines.</param>
    private static void ReadGlyphs(PdfMarkedContentPage content, List<SemanticArtifact> lines)
    {
        var text = new StringBuilder();
        var bounds = default(PdfViewerRect);
        var glyphs = content.Glyphs;
        for (var i = 0; i < glyphs.Length; i++)
        {
            var glyph = glyphs[i];
            var joins = text.Length > 0 && glyph.IsArtifact && Math.Abs(glyph.Bounds.Top - bounds.Top) < glyph.FontSize * LineShare;
            if (!joins)
            {
                Flush(text, bounds, lines);
                bounds = glyph.Bounds;
            }

            if (!glyph.IsArtifact)
            {
                continue;
            }

            _ = joins && glyph.Bounds.Left - bounds.Right > glyph.FontSize * SpaceShare ? text.Append(' ') : text;
            _ = text.Append(content.GetText(i));
            bounds = Union(bounds, glyph.Bounds);
        }

        Flush(text, bounds, lines);
    }

    /// <summary>Adds the gathered line, if it has text.</summary>
    /// <param name="text">The line's text; it is cleared.</param>
    /// <param name="bounds">The line's bounds.</param>
    /// <param name="lines">Receives the line.</param>
    private static void Flush(StringBuilder text, PdfViewerRect bounds, List<SemanticArtifact> lines)
    {
        var line = text.ToString().Trim();
        _ = text.Clear();
        if (line.Length > 0)
        {
            lines.Add(new(line, bounds));
        }
    }

    /// <summary>Gets the smallest rectangle holding two.</summary>
    /// <param name="a">The first.</param>
    /// <param name="b">The second.</param>
    /// <returns>The union.</returns>
    private static PdfViewerRect Union(PdfViewerRect a, PdfViewerRect b) =>
        new(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
}
