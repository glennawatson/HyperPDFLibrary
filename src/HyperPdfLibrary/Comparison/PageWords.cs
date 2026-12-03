// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Comparison;

/// <summary>A page's words in reading order, with where each starts in the page text, for comparing.</summary>
[DebuggerDisplay("PageWords: {Words.Count} words")]
internal sealed class PageWords
{
    /// <summary>The page's text.</summary>
    private readonly PdfTextPage _page;

    /// <summary>Initializes a new instance of the <see cref="PageWords"/> class.</summary>
    /// <param name="page">The page's text.</param>
    /// <param name="rotation">The page's rotation in degrees.</param>
    internal PageWords(PdfTextPage page, int rotation)
    {
        _page = page;
        Rotation = rotation;
        var text = page.Text;
        var i = 0;
        while (i < text.Length)
        {
            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            var start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            if (i > start)
            {
                Words.Add(new(text[start..i], start, i - start));
            }
        }

        foreach (var word in Words)
        {
            Counts[word.Text] = Counts.GetValueOrDefault(word.Text) + 1;
        }
    }

    /// <summary>Gets the words.</summary>
    internal List<Word> Words { get; } = [];

    /// <summary>Gets how many times each word is on the page.</summary>
    internal Dictionary<string, int> Counts { get; } = [with(StringComparer.Ordinal)];

    /// <summary>Gets the page's rotation in degrees.</summary>
    internal int Rotation { get; }

    /// <summary>Measures how many of their words two pages share, counting repeats, as a share of the larger page.</summary>
    /// <param name="a">The first page.</param>
    /// <param name="b">The second page.</param>
    /// <returns>The share, from 0 to 1; two empty pages are the same.</returns>
    internal static float Similarity(PageWords a, PageWords b)
    {
        var larger = Math.Max(a.Words.Count, b.Words.Count);
        if (larger == 0)
        {
            return 1F;
        }

        var shared = 0;
        foreach (var (word, count) in a.Counts)
        {
            shared += Math.Min(count, b.Counts.GetValueOrDefault(word));
        }

        return (float)shared / larger;
    }

    /// <summary>Gets the words of a run as text, and their rectangles.</summary>
    /// <param name="first">The first word.</param>
    /// <param name="count">How many words.</param>
    /// <param name="rects">Receives the rectangles.</param>
    /// <returns>The words joined with spaces.</returns>
    internal string Describe(int first, int count, List<PdfRectangle> rects)
    {
        var words = new string[count];
        for (var i = 0; i < count; i++)
        {
            var word = Words[first + i];
            words[i] = word.Text;
            var start = _page.CharIndexFromTextIndex(word.Start);
            var end = _page.CharIndexFromTextIndex(word.Start + word.Length - 1);
            if (start >= 0 && end >= start)
            {
                _page.GetRects(start, end - start + 1, rects);
            }
        }

        return string.Join(' ', words);
    }

    /// <summary>A word of the page.</summary>
    /// <param name="Text">The word.</param>
    /// <param name="Start">Where it starts in the page text.</param>
    /// <param name="Length">Its length.</param>
    internal readonly record struct Word(string Text, int Start, int Length);
}
