// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.TextLayer;

/// <summary>Sorts recognised words into kept, low confidence and duplicates of the page's own text, on the page as shown.</summary>
[DebuggerDisplay("PageWords: {Kept.Count} kept")]
internal sealed class PageWords
{
    /// <summary>Half, for centres.</summary>
    private const float Half = 0.5F;

    /// <summary>The page's marked content.</summary>
    private readonly PdfMarkedContentPage _content;

    /// <summary>The lowest confidence kept.</summary>
    private readonly float _minimumConfidence;

    /// <summary>Initializes a new instance of the <see cref="PageWords"/> class.</summary>
    /// <param name="content">The page's marked content.</param>
    /// <param name="minimumConfidence">The lowest confidence kept.</param>
    internal PageWords(PdfMarkedContentPage content, float minimumConfidence)
    {
        _content = content;
        _minimumConfidence = minimumConfidence;
    }

    /// <summary>Gets the words kept.</summary>
    internal List<PdfOcrWord> Kept { get; } = [];

    /// <summary>Gets the words dropped for low confidence.</summary>
    internal List<PdfOcrWord> LowConfidence { get; } = [];

    /// <summary>Gets the words dropped because the page already has text there.</summary>
    internal List<PdfOcrWord> Duplicates { get; } = [];

    /// <summary>Maps a region's words from its pixels onto the page and sorts them.</summary>
    /// <param name="region">The region.</param>
    /// <param name="words">The words, in the region's pixels.</param>
    internal void Add(PdfOcrRegion region, IReadOnlyList<PdfOcrWord> words)
    {
        // The rendered tile starts at whole pixels, so words are measured from there rather than from the region's exact edge.
        var originX = MathF.Floor(region.Bounds.Left * region.Scale) / region.Scale;
        var originY = MathF.Floor(region.Bounds.Top * region.Scale) / region.Scale;
        foreach (var word in words)
        {
            if (string.IsNullOrWhiteSpace(word.Text))
            {
                continue;
            }

            var b = word.Bounds;
            var placed = word with { Bounds = new(originX + (b.Left / region.Scale), originY + (b.Top / region.Scale), originX + (b.Right / region.Scale), originY + (b.Bottom / region.Scale)) };
            Sort(placed);
        }
    }

    /// <summary>Puts a placed word in its list.</summary>
    /// <param name="word">The word, on the page as shown.</param>
    private void Sort(in PdfOcrWord word)
    {
        if (word.Confidence < _minimumConfidence)
        {
            LowConfidence.Add(word);
            return;
        }

        (HasText(word.Bounds) ? Duplicates : Kept).Add(word);
    }

    /// <summary>Determines whether the page already has a glyph whose centre is inside a box.</summary>
    /// <param name="box">The box.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private bool HasText(PdfViewerRect box)
    {
        foreach (var glyph in _content.Glyphs)
        {
            var x = (glyph.Bounds.Left + glyph.Bounds.Right) * Half;
            var y = (glyph.Bounds.Top + glyph.Bounds.Bottom) * Half;
            if (x >= box.Left && x <= box.Right && y >= box.Top && y <= box.Bottom)
            {
                return true;
            }
        }

        return false;
    }
}
