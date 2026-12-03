// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Comparison;

/// <summary>Finds the runs of words that differ between two pages from their longest common sequence of words.</summary>
internal static class WordDiff
{
    /// <summary>The most word pairs compared exactly; larger pages are compared as one change past their common start and end.</summary>
    private const long MostCells = 4_000_000;

    /// <summary>Finds the changes.</summary>
    /// <param name="before">The first page.</param>
    /// <param name="after">The second page.</param>
    /// <returns>The changes, in reading order.</returns>
    internal static List<PdfTextChange> Compare(PageWords before, PageWords after)
    {
        var a = before.Words;
        var b = after.Words;
        var start = 0;
        while (start < a.Count && start < b.Count && a[start].Text == b[start].Text)
        {
            start++;
        }

        var endA = a.Count;
        var endB = b.Count;
        while (endA > start && endB > start && a[endA - 1].Text == b[endB - 1].Text)
        {
            endA--;
            endB--;
        }

        var changes = new List<PdfTextChange>();
        if ((long)(endA - start) * (endB - start) > MostCells)
        {
            AddChange(before, after, (start, endA), (start, endB), changes);
            return changes;
        }

        var common = Common(a, b, start, endA, endB);
        var (i, j) = (start, start);
        foreach (var (ci, cj) in common)
        {
            AddChange(before, after, (i, ci), (j, cj), changes);
            (i, j) = (ci + 1, cj + 1);
        }

        AddChange(before, after, (i, endA), (j, endB), changes);
        return changes;
    }

    /// <summary>Finds the pairs of equal words of the longest common sequence of two ranges.</summary>
    /// <param name="a">The first words.</param>
    /// <param name="b">The second words.</param>
    /// <param name="start">Where both ranges start.</param>
    /// <param name="endA">Where the first range ends.</param>
    /// <param name="endB">Where the second range ends.</param>
    /// <returns>The pairs, in order.</returns>
    private static List<(int A, int B)> Common(List<PageWords.Word> a, List<PageWords.Word> b, int start, int endA, int endB)
    {
        var rows = endA - start;
        var columns = endB - start;
        var lengths = new int[rows + 1][];
        for (var i = 0; i <= rows; i++)
        {
            lengths[i] = new int[columns + 1];
        }

        for (var i = rows - 1; i >= 0; i--)
        {
            for (var j = columns - 1; j >= 0; j--)
            {
                lengths[i][j] = a[start + i].Text == b[start + j].Text ? lengths[i + 1][j + 1] + 1 : Math.Max(lengths[i + 1][j], lengths[i][j + 1]);
            }
        }

        var pairs = new List<(int A, int B)>();
        var (x, y) = (0, 0);
        while (x < rows && y < columns)
        {
            if (a[start + x].Text == b[start + y].Text)
            {
                pairs.Add((start + x, start + y));
                x++;
                y++;
            }
            else if (lengths[x + 1][y] >= lengths[x][y + 1])
            {
                x++;
            }
            else
            {
                y++;
            }
        }

        return pairs;
    }

    /// <summary>Adds a change for two ranges of words, when either has any.</summary>
    /// <param name="before">The first page.</param>
    /// <param name="after">The second page.</param>
    /// <param name="a">The first page's range.</param>
    /// <param name="b">The second page's range.</param>
    /// <param name="changes">Receives the change.</param>
    private static void AddChange(PageWords before, PageWords after, (int Start, int End) a, (int Start, int End) b, List<PdfTextChange> changes)
    {
        var deleted = a.End - a.Start;
        var inserted = b.End - b.Start;
        if (deleted == 0 && inserted == 0)
        {
            return;
        }

        var beforeRects = new List<PdfRectangle>();
        var afterRects = new List<PdfRectangle>();
        var beforeText = before.Describe(a.Start, deleted, beforeRects);
        var afterText = after.Describe(b.Start, inserted, afterRects);
        var kind = PdfTextChangeKind.Replaced;
        if (deleted == 0)
        {
            kind = PdfTextChangeKind.Inserted;
        }
        else if (inserted == 0)
        {
            kind = PdfTextChangeKind.Deleted;
        }

        changes.Add(new(kind, beforeText, afterText, beforeRects, afterRects));
    }
}
