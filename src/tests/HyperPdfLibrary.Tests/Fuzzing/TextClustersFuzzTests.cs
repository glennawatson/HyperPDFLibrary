// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks grapheme boundaries that cross words in the cluster bitmap.</summary>
public sealed class TextClustersFuzzTests
{
    /// <summary>Long mark sequences stay in their cluster on either side of a typed separator.</summary>
    [Test]
    public void LongClustersRetainAllTheirMarks() =>
        Gen.Select(Gen.Int[0, FuzzInputs.MaximumTokens], Gen.Int[0, FuzzInputs.MaximumTokens], Gen.OneOf('!', 'A', '9')).Sample(static (left, right, separator) =>
        {
            var text = $"a{new string('\u0301', left)}{separator}{new string('\u0300', right)}";
            var starts = TextClusters.FindStarts(text);
            for (var i = 0; i < text.Length; i++)
            {
                var first = i <= left ? 0 : left + 1;
                var end = i <= left ? left + 1 : text.Length;
                if (TextClusters.StartOf(starts, i) != first || TextClusters.EndOf(starts, text.Length, i) != end)
                {
                    return false;
                }
            }

            return TextClusters.IsPlain(text) == (left == 0 && right == 0);
        });

    /// <summary>The supported Indic linkers only join a following letter in a conjunct-forming block.</summary>
    [Test]
    public void LinkersJoinConsonants() =>
        Gen.Select(Gen.OneOf('\u094D', '\u09CD', '\u0ACD', '\u0B4D', '\u0C4D', '\u0D4D'), Gen.OneOf('क', 'ক', 'ક', 'କ', 'క', 'ക')).Sample(static (linker, next) =>
        {
            ReadOnlySpan<char> pair = [linker, next];
            return TextClusters.IsInsideConjunct(pair, 1) && !TextClusters.IsInsideConjunct(pair, 0)
                && !TextClusters.IsInsideConjunct([linker, '!'], 1) && !TextClusters.IsInsideConjunct([linker, 'A'], 1)
                && !TextClusters.IsInsideConjunct([linker, '日'], 1) && !TextClusters.IsInsideConjunct(['A', next], 1);
        });
}
