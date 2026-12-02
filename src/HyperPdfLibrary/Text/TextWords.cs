// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Text;

/// <summary>Splits a text page into words.</summary>
internal static class TextWords
{
    /// <summary>Visits each word of a page in character order.</summary>
    /// <typeparam name="TState">The type of the caller's state.</typeparam>
    /// <param name="page">The page.</param>
    /// <param name="state">The state handed to each visit.</param>
    /// <param name="visit">Receives each word's characters and box.</param>
    internal static void Visit<TState>(PdfTextPage page, TState state, Action<TState, PdfTextRange, PdfRectangle> visit)
    {
        var chars = page.Chars;
        var start = -1;
        var box = default(PdfRectangle);
        var hasBox = false;
        for (var i = 0; i <= chars.Length; i++)
        {
            if (i < chars.Length && !IsSeparator(chars[i].Unicode))
            {
                start = start < 0 ? i : start;
                box = Extend(box, ref hasBox, chars[i]);
                continue;
            }

            // A run of characters that adds nothing to the page text, such as unmapped glyphs, is not a word.
            if (start >= 0 && !page.GetTextSpan(start, i - start).IsEmpty)
            {
                visit(state, new(start, i - start), hasBox ? box : default);
            }

            start = -1;
            hasBox = false;
        }
    }

    /// <summary>Grows a word's box by a character, leaving it as it is for a generated character, whose box is only a point.</summary>
    /// <param name="box">The box so far.</param>
    /// <param name="hasBox">Whether the word has a shown character yet; set when this one is.</param>
    /// <param name="character">The character.</param>
    /// <returns>The new box.</returns>
    private static PdfRectangle Extend(in PdfRectangle box, ref bool hasBox, in PdfTextChar character)
    {
        if (character.IsGenerated)
        {
            return box;
        }

        var grown = hasBox ? TextGeometry.Union(box, character.Box) : TextGeometry.Normalize(character.Box);
        hasBox = true;
        return grown;
    }

    /// <summary>Determines whether a character ends a word.</summary>
    /// <param name="unicode">The character.</param>
    /// <returns><see langword="true"/> for whitespace and for a glyph with neither text nor a code.</returns>
    private static bool IsSeparator(char unicode) => unicode == '\0' || char.IsWhiteSpace(unicode);
}
