// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks decomposition and stable reordering in the library's Unicode tables.</summary>
public sealed class TextNormalizationFuzzTests
{
    /// <summary>Decomposing twice does not change any character introduced by the first decomposition.</summary>
    [Test]
    public void DecompositionsAreComplete() =>
        Gen.Select(Gen.Char, Gen.OneOf('A', 'é', 'ﬃ', '가', 'ﷺ', 'Ⓐ', 'à'), Gen.Bool).Sample(static (random, known, compatibility) =>
        {
            Span<char> parts = stackalloc char[TextUnicodeData.LongestCompatibility];
            Span<char> second = stackalloc char[TextUnicodeData.LongestCompatibility];
            ReadOnlySpan<char> source = [random, known];
            var length = 0;
            foreach (var value in source)
            {
                var count = TextNormalization.Decompose(value, compatibility, parts);
                length += Math.Max(1, count);
                foreach (var part in parts[..count])
                {
                    if (count > TextNormalization.LongestDecomposition(compatibility) || TextNormalization.Decompose(part, compatibility, second) != 0)
                    {
                        return false;
                    }
                }
            }

            return length == TextNormalization.DecomposedLength(source, compatibility);
        });

    /// <summary>Reordering keeps source indexes, does not move starters and is idempotent.</summary>
    [Test]
    public void ReorderingCarriesSourceIndexes() =>
        Gen.OneOf('A', 'z', 'é', '\u0300', '\u0315', '\u0327', '\u0345', '\u0334').Array[0, FuzzInputs.MaximumTokens].Sample(static input =>
        {
            var chars = (char[])input.Clone();
            var map = Enumerable.Range(0, input.Length).ToArray();
            TextNormalization.Reorder(chars, map);
            var result = (char[])chars.Clone();
            TextNormalization.Reorder(result);
            for (var i = 0; i < chars.Length; i++)
            {
                var rank = TextNormalization.CombiningClass(chars[i]);
                if (chars[i] != input[map[i]] || (rank == 0 && map[i] != i) || (i > 0 && rank != 0 && TextNormalization.CombiningClass(chars[i - 1]) > rank))
                {
                    return false;
                }
            }

            return result.AsSpan().SequenceEqual(chars);
        });
}
