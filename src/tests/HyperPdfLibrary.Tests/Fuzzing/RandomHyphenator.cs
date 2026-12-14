// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>A hyphenator that offers good and bad break points, or throws.</summary>
/// <param name="mode">How it behaves, below <see cref="Modes"/>.</param>
internal sealed class RandomHyphenator(int mode) : IPdfHyphenator
{
    /// <summary>The number of ways of behaving.</summary>
    internal const int Modes = 4;

    /// <summary>The mode that splits a word in two halves, and the number of halves.</summary>
    private const int Halves = 2;

    /// <summary>Break points every other letter.</summary>
    private static readonly int[] Regular = [2, 4, 6, 8];

    /// <summary>The one break point offered for a named language.</summary>
    private static readonly int[] Early = [3];

    /// <inheritdoc/>
    public IReadOnlyList<int> FindBreaks(string word, string? language) => mode switch
    {
        0 => Regular,
        1 => [word.Length, -1, Early[0], Early[0], Regular[0], word.Length - 1],
        Halves => language is null ? [word.Length / Halves] : Early,
        _ => int.IsEvenInteger(word.Length) ? throw new InvalidOperationException("No dictionary.") : Early,
    };
}
