// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Text;

/// <summary>
/// Folded page text held in caller-owned buffers, so a search can fold and scan a page without allocating a string or a map
/// for it. It reads like <see cref="FoldedText"/>.
/// </summary>
/// <param name="text">The folded characters.</param>
/// <param name="map">The page text index of each folded character, or empty when folded characters keep their indexes.</param>
/// <param name="sourceLength">The length of the page text before folding.</param>
/// <param name="order">Positions before reordering marks, or empty when no marks moved.</param>
internal readonly ref struct FoldedView(ReadOnlySpan<char> text, ReadOnlySpan<int> map, int sourceLength, ReadOnlySpan<int> order)
{
    /// <summary>The prior position of each reordered character.</summary>
    private readonly ReadOnlySpan<int> _order = order;

    /// <summary>Gets the folded characters.</summary>
    internal ReadOnlySpan<char> Text { get; } = text;

    /// <summary>Gets the page text index of each folded character, or empty when folded characters keep their indexes.</summary>
    internal ReadOnlySpan<int> Map { get; } = map;

    /// <summary>Gets the length of the page text before folding.</summary>
    internal int SourceLength { get; } = sourceLength;

    /// <summary>Finds the smallest source range covering all matched characters and any marks dropped after them.</summary>
    /// <param name="start">The first folded character.</param>
    /// <param name="end">The position after the last folded character.</param>
    /// <returns>The matched range in source order.</returns>
    internal PdfTextRange SourceRange(int start, int end)
    {
        var last = end - 1;
        if (!_order.IsEmpty)
        {
            var positions = _order[start..end];
            start = positions[0];
            last = start;
            foreach (var position in positions[1..])
            {
                start = Math.Min(start, position);
                last = Math.Max(last, position);
            }
        }

        if (Map.IsEmpty)
        {
            return new(start, (last + 1 == Text.Length ? SourceLength : last + 1) - start);
        }

        var next = last + 1 < Map.Length ? Map[last + 1] : SourceLength;
        return new(Map[start], Math.Max(Map[last] + 1, next) - Map[start]);
    }
}
