// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Export;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks paragraph boundaries and citation positions when two pages are joined.</summary>
public sealed class ChunkUnitFuzzTests
{
    /// <summary>Trailing whitespace does not end a sentence, but whitespace alone is not an unfinished sentence.</summary>
    [Test]
    public void LastNonSpaceDecidesContinuation() =>
        Gen.Select(Gen.OneOf(string.Empty, "word", ".", "!", "?", ":", ";"), Gen.OneOf(string.Empty, "\t", " ", "\u2002")).Sample(static (text, spaces) =>
            new ChunkUnit(text + spaces, [], []).EndsMidSentence == (text == "word"));

    /// <summary>Citations from the following page move past the joining space and clip back to their original range.</summary>
    [Test]
    public void JoinPreservesSourceOffsets() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (firstLength, secondLength) =>
        {
            var first = new string('a', firstLength);
            var second = new string('b', secondLength + 1);
            PdfChunkCitation origin = new(0, second.Length, 1, default, default);
            PdfChunkLink link = new(second, "/next");
            var joined = new ChunkUnit(first, [new(0, first.Length, 0, default, default)], []);
            joined.Continue(new(second, [origin], [link]));
            var clipped = ChunkUnit.Clip(joined.Citations, first.Length + 1, joined.Text.Length);
            return joined.Text == $"{first} {second}" && clipped.SequenceEqual([origin]) && joined.Links.SequenceEqual([link]);
        });
}
