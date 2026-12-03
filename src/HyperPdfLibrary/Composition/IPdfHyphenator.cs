// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Finds where a word may be hyphenated, for paragraphs that turn on <see cref="PdfParagraphFormat.Hyphenate"/>. The library
/// ships no dictionaries and fetches none; the caller supplies the rules for the languages it needs. The same word and language
/// must always give the same places, so the layout is the same on every machine.
/// </summary>
public interface IPdfHyphenator
{
    /// <summary>Finds the places a word may be hyphenated.</summary>
    /// <param name="word">The word, without spaces or punctuation round it.</param>
    /// <param name="language">The paragraph's language as a BCP 47 tag, such as <c>en-GB</c>, or <see langword="null"/> when none is set.</param>
    /// <returns>The offsets in the word, from 1 to its length less 1, before which a hyphen may break the line; empty for none.</returns>
    IReadOnlyList<int> FindBreaks(string word, string? language);
}
