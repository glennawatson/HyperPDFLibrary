// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Comparison;

/// <summary>
/// Pairs the pages of two documents in order, so an inserted or deleted page does not make every later page look changed: the
/// pairing keeps the order and gets the most shared words over all pairs. Unpaired pages with the same text are then paired as moved.
/// </summary>
internal static class PageAlignment
{
    /// <summary>The share of words a deleted and an inserted page must share to be one moved page.</summary>
    private const float MovedMatch = 0.95F;

    /// <summary>How close two scores must be to count as equal when reading the pairing back.</summary>
    private const float ScoreTolerance = 1e-4F;

    /// <summary>Pairs the pages.</summary>
    /// <param name="before">The first document's pages.</param>
    /// <param name="after">The second document's pages.</param>
    /// <param name="threshold">The share of words a pair must share.</param>
    /// <param name="cancellationToken">Cancels the pairing.</param>
    /// <returns>The pairs in the second document's order, deleted pages where they were.</returns>
    internal static List<PagePair> Align(List<PageWords> before, List<PageWords> after, float threshold, CancellationToken cancellationToken)
    {
        var similarity = new float[before.Count][];
        for (var i = 0; i < before.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            similarity[i] = new float[after.Count];
            for (var j = 0; j < after.Count; j++)
            {
                similarity[i][j] = PageWords.Similarity(before[i], after[j]);
            }
        }

        var score = Score(similarity, before.Count, after.Count, threshold);
        var pairs = Trace(similarity, score, threshold);
        PairMoved(pairs, similarity);
        return pairs;
    }

    /// <summary>Works out the best total similarity of in-order pairings of every suffix of the two documents.</summary>
    /// <param name="similarity">The similarity of each pair of pages.</param>
    /// <param name="rows">The first document's page count.</param>
    /// <param name="columns">The second document's page count.</param>
    /// <param name="threshold">The share of words a pair must share.</param>
    /// <returns>The suffix scores.</returns>
    private static float[][] Score(float[][] similarity, int rows, int columns, float threshold)
    {
        var score = new float[rows + 1][];
        for (var i = 0; i <= rows; i++)
        {
            score[i] = new float[columns + 1];
        }

        for (var i = rows - 1; i >= 0; i--)
        {
            for (var j = columns - 1; j >= 0; j--)
            {
                var pair = similarity[i][j];
                var paired = pair >= threshold ? score[i + 1][j + 1] + pair : float.MinValue;
                score[i][j] = Math.Max(paired, Math.Max(score[i + 1][j], score[i][j + 1]));
            }
        }

        return score;
    }

    /// <summary>Reads the pairing forward from the start so tied runs of identical pages pair their leading pages first.</summary>
    /// <param name="similarity">The similarity of each pair.</param>
    /// <param name="score">The suffix scores.</param>
    /// <param name="threshold">The share of words a pair must share.</param>
    /// <returns>The pairs, in order.</returns>
    private static List<PagePair> Trace(float[][] similarity, float[][] score, float threshold)
    {
        var rows = score.Length - 1;
        var columns = score[0].Length - 1;
        var pairs = new List<PagePair>(Math.Max(rows, columns));
        var i = 0;
        var j = 0;
        while (i < rows || j < columns)
        {
            if (IsPaired(similarity, score, threshold, i, j))
            {
                pairs.Add(new(i, j, similarity[i][j], false));
                i++;
                j++;
            }
            else if (j < columns && (i == rows || score[i][j + 1] >= score[i + 1][j]))
            {
                pairs.Add(new(-1, j, 0F, false));
                j++;
            }
            else
            {
                pairs.Add(new(i, -1, 0F, false));
                i++;
            }
        }

        return pairs;
    }

    /// <summary>Determines whether the best score at a cell came from pairing its two pages.</summary>
    /// <param name="similarity">The similarity of each pair.</param>
    /// <param name="score">The suffix scores.</param>
    /// <param name="threshold">The share of words a pair must share.</param>
    /// <param name="i">The cell's row.</param>
    /// <param name="j">The cell's column.</param>
    /// <returns><see langword="true"/> when the pages are paired.</returns>
    private static bool IsPaired(float[][] similarity, float[][] score, float threshold, int i, int j)
    {
        if (i >= similarity.Length || j >= similarity[i].Length)
        {
            return false;
        }

        var pair = similarity[i][j];
        return pair >= threshold && MathF.Abs(score[i][j] - (score[i + 1][j + 1] + pair)) < ScoreTolerance;
    }

    /// <summary>Pairs a deleted page with an inserted page of the same text as one moved page, kept where the inserted page is.</summary>
    /// <param name="pairs">The pairs; it is changed.</param>
    /// <param name="similarity">The similarity of each pair.</param>
    private static void PairMoved(List<PagePair> pairs, float[][] similarity)
    {
        var d = 0;
        while (d < pairs.Count)
        {
            var inserted = pairs[d].After >= 0 ? -1 : FindInserted(pairs, similarity[pairs[d].Before]);
            if (inserted < 0)
            {
                d++;
                continue;
            }

            var deleted = pairs[d].Before;
            var after = pairs[inserted].After;
            pairs[inserted] = new(deleted, after, similarity[deleted][after], true);
            pairs.RemoveAt(d);
        }
    }

    /// <summary>Finds the first inserted page with the same text as a deleted page.</summary>
    /// <param name="pairs">The pairs.</param>
    /// <param name="row">The deleted page's similarity to each page of the second document.</param>
    /// <returns>The inserted page's place in the pairs, or -1.</returns>
    private static int FindInserted(List<PagePair> pairs, float[] row)
    {
        for (var p = 0; p < pairs.Count; p++)
        {
            if (pairs[p].Before < 0 && row[pairs[p].After] >= MovedMatch)
            {
                return p;
            }
        }

        return -1;
    }

    /// <summary>A page of the first document paired with one of the second.</summary>
    /// <param name="Before">The first document's page, or -1 for an inserted page.</param>
    /// <param name="After">The second document's page, or -1 for a deleted page.</param>
    /// <param name="Similarity">The share of words they share.</param>
    /// <param name="Moved">Whether the page moved.</param>
    internal readonly record struct PagePair(int Before, int After, float Similarity, bool Moved);
}
