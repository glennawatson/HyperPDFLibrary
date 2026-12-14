// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Text;

/// <summary>
/// A search query prepared once with the library's text search rules, such as accent and case folding and whitespace
/// matching, and then found in any number of texts. It suits text the caller already holds, such as page text kept in a
/// search index, so every text is matched the same way a document search matches its pages.
/// </summary>
[DebuggerDisplay("PdfTextQuery: {Options}")]
public sealed class PdfTextQuery
{
    /// <summary>The folded and whitespace-normalised query.</summary>
    private readonly char[] _prepared;

    /// <summary>Initializes a new instance of the <see cref="PdfTextQuery"/> class.</summary>
    /// <param name="prepared">The prepared query.</param>
    /// <param name="options">The search options.</param>
    private PdfTextQuery(char[] prepared, PdfTextSearchOptions options)
    {
        _prepared = prepared;
        Options = options;
    }

    /// <summary>Gets the search options the query was prepared with.</summary>
    public PdfTextSearchOptions Options { get; }

    /// <summary>Gets a value indicating whether the query has nothing to find, such as a query of only spaces.</summary>
    public bool IsEmpty => _prepared.Length == 0;

    /// <summary>Prepares a query.</summary>
    /// <param name="query">The words to find.</param>
    /// <param name="options">The search options.</param>
    /// <returns>The prepared query.</returns>
    public static PdfTextQuery Create(ReadOnlySpan<char> query, PdfTextSearchOptions options)
    {
        var capacity = TextNormalization.DecomposedLength(query, (options & PdfTextSearchOptions.FoldCompatibility) != 0);
        var buffer = capacity == 0 ? [] : new char[capacity];
        var length = TextSearch.Prepare(query, buffer, options);
        return new(length == buffer.Length ? buffer : buffer.AsSpan(0, length).ToArray(), options);
    }

    /// <summary>Finds every match of the query in a text.</summary>
    /// <typeparam name="TState">The caller's state, passed to <paramref name="found"/> so it needs no closure.</typeparam>
    /// <param name="text">The text to search.</param>
    /// <param name="state">The value passed to <paramref name="found"/>.</param>
    /// <param name="found">Receives the first and last character indexes of each match in <paramref name="text"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="found"/> is <see langword="null"/>.</exception>
    public void FindIn<TState>(ReadOnlySpan<char> text, TState state, Action<TState, int, int> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        if (_prepared.Length == 0 || text.IsEmpty)
        {
            return;
        }

        using var folded = TextFolding.FoldPooled(text, Options);
        TextSearch.FindPrepared(folded.View, _prepared, Options, state, found);
    }
}
