// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that searches highlight source characters even when folding changes their number or order.</summary>
public sealed class TextFoldingFuzzTests
{
    /// <summary>Both query entry points return the original indexes of canonically reordered marks.</summary>
    [Test]
    public void ReorderedMarksKeepSourceRanges() => Gen.Int[0, FuzzInputs.MaximumTokens].Sample(static prefix =>
    {
        var lead = new string('x', prefix);
        const string high = "\u0315";
        const string low = "\u0327";
        var source = $"{lead}a{high}{low}";
        return Matches(source, high, PdfTextSearchOptions.None, new(prefix + 1, 1))
            && TextFolding.Fold(source, PdfTextSearchOptions.None).View.SourceRange(prefix + 1, source.Length - 1) == new PdfTextRange(source.Length - 1, 1)
            && Matches(source, low, PdfTextSearchOptions.None, null)
            && Matches(source, low + high, PdfTextSearchOptions.None, new(prefix + 1, (high + low).Length))
            && Matches(source, " a ", PdfTextSearchOptions.IgnoreDiacritics, new(prefix, source.Length - prefix))
            && Matches(source, source, PdfTextSearchOptions.None, new(0, source.Length))
            && Matches($"{lead}a  ", "a b", PdfTextSearchOptions.None, null);
    });

    /// <summary>
    /// A whole-word search rejects a match that a letter continues, on whichever side the query itself starts or ends with a
    /// letter. Every pairing of query edges and neighbours is built on each run.
    /// </summary>
    [Test]
    public void WholeWordSearchLooksOnlyPastLetterEdges() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
                Gen.Const(shape.Pick("a", ".")),
                Gen.Const(shape.Pick("b", ".")),
                Gen.Const(shape.Pick(string.Empty, "z", " ")),
                Gen.Const(shape.Pick(string.Empty, "z", " ")),
                Gen.Int[1, FuzzInputs.MaximumTokens]))
            .Sample(static (first, last, before, after, length) =>
            {
                var query = $"{first}{new string('q', length)}{last}";
                var split = (first != "." && before == "z") || (last != "." && after == "z");
                return Matches($"{before}{query}{after}", query, PdfTextSearchOptions.WholeWord, split ? null : new(before.Length, query.Length));
            });

    /// <summary>Single-character folding preserves case on request and normalises typographic variants.</summary>
    [Test]
    public void TypographicFormsFoldToAscii() => Gen.Bool.Sample(static matchCase =>
    {
        const string variants = "！Ａ～\u00A0\u2000\u2005\u200A\u202F\u205F\u3000‘’‚‛“”„‟‐―−﹘﹣－";
        const string plain = "!A~       ''''\"\"\"\"------";
        var options = PdfTextSearchOptions.FoldCompatibility | (matchCase ? PdfTextSearchOptions.MatchCase : PdfTextSearchOptions.None);
        for (var i = 0; i < variants.Length; i++)
        {
            if (!TextFolding.TryFold(variants[i], options, out var result) || result != (matchCase ? plain[i] : char.ToLowerInvariant(plain[i])))
            {
                return false;
            }
        }

        var buffer = new char[TextUnicodeData.LongestCompatibility];
        return TextFolding.Fold("é", buffer, options) == "e\u0301".Length
            && TextFolding.Fold("é", buffer, options | PdfTextSearchOptions.IgnoreDiacritics) == 1;
    });

    /// <summary>Pooled, owned and caller-provided buffers agree for ASCII and varying sequences of expanded or omitted characters.</summary>
    [Test]
    public void BufferFormsAgree() => Gen.Select(Gen.OneOf("A", "Z", "é", "!", "Æ", "\u0315", "\u0327", "ﬆ", "~").Array[0, FuzzInputs.MaximumTokens], Gen.Byte)
        .Sample(static (pieces, flags) =>
        {
            var source = string.Concat(pieces);
            var options = (PdfTextSearchOptions)flags & TextFolding.FoldOptions;
            var buffer = new char[TextNormalization.DecomposedLength(source, (options & PdfTextSearchOptions.FoldCompatibility) != 0)];
            var length = TextFolding.Fold(source, buffer, options);
            var owned = TextFolding.Fold(source, options);
            using var pooled = TextFolding.FoldPooled(source, options);
            var identity = new FoldedText(source, null);
            if (!pooled.View.Text.SequenceEqual(buffer.AsSpan(0, length)) || !pooled.View.Text.SequenceEqual(owned.Text)
                || !identity.View.Text.SequenceEqual(source))
            {
                return false;
            }

            for (var i = 0; i < length; i++)
            {
                if (pooled.View.SourceRange(i, i + 1) != owned.View.SourceRange(i, i + 1))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>An undersized lease reports failure for both bulk and per-character writes.</summary>
    [Test]
    public void RejectsAnUndersizedLease() => Gen.Bool.Sample(static ascii =>
    {
        var buffer = ArrayPool<char>.Shared.Rent(1);
        var source = new string(ascii ? 'x' : 'é', buffer.Length + 1);
        try
        {
            using var unused = TextFolding.FoldRented(source, default, buffer);
            return false;
        }
        catch (ArgumentOutOfRangeException) when (ascii)
        {
            return true;
        }
        catch (IndexOutOfRangeException) when (!ascii)
        {
            return true;
        }
    });

    /// <summary>Checks the prepared and cached search paths against one expected source range.</summary>
    /// <param name="source">The original, unfolded text.</param>
    /// <param name="query">The characters to find.</param>
    /// <param name="options">The folding options.</param>
    /// <param name="expected">The expected source range.</param>
    /// <returns>Whether both searches returned exactly this range.</returns>
    private static bool Matches(string source, string query, PdfTextSearchOptions options, PdfTextRange? expected)
    {
        var fromString = new List<PdfTextRange>();
        var fromPage = new List<PdfTextRange>();
        PdfTextQuery.Create(query, options).FindIn(source, fromString, static (list, first, last) => list.Add(new(first, last - first + 1)));
        TextSearch.FindAll(TextFolding.Fold(source, options), query, options, fromPage, static (list, first, last) => list.Add(new(first, last - first + 1)));
        return fromPage.SequenceEqual(fromString) && (expected is null ? fromPage.Count == 0 : fromPage.Count == 1 && fromPage[0] == expected);
    }
}
