// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Export;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that overlap consumes chunk capacity without losing new text or its citations.</summary>
public sealed class ChunkBuilderFuzzTests
{
    /// <summary>The overlap must be strictly less than half the chunk width.</summary>
    private const int OverlapDivisor = 2;

    /// <summary>A new heading replaces earlier headings at the same or deeper level even when intermediate levels were skipped.</summary>
    [Test]
    public void HeadingHierarchyUsesActualLevels() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (offset, nesting) =>
        {
            var level = offset + 1;
            const string finalHeading = "three";
            var builder = new ChunkBuilder(PdfChunkOptions.Default);
            builder.StartSection(level, "one");
            builder.Add(new("first", [], []));
            builder.StartSection(level + 1, "two");
            builder.Add(new("second", [], []));
            builder.StartSection(nesting ? level + 1 : level, finalHeading);
            builder.Add(new("third", [], []));
            builder.Finish();
            var chunks = builder.Take();
            string[] labels = nesting ? ["one", finalHeading] : [finalHeading];
            return chunks[0].Headings.SequenceEqual(["one"]) && chunks[1].Headings.SequenceEqual(["one", "two"])
                && chunks[^1].Headings.SequenceEqual(labels) && chunks.TrueForAll(static chunk => chunk.FirstPage == -1 && chunk.LastPage == -1);
        });

    /// <summary>A new block starts without stale overlap when a separator would consume the entire remaining capacity.</summary>
    [Test]
    public void TinyChunksKeepTheNewBlockAndItsCitation() =>
        Gen.Byte.Sample(static page =>
        {
            const int width = 3;
            var builder = new ChunkBuilder(new() { MaximumCharacters = width, OverlapCharacters = 1 });
            builder.Add(new("abc", [new(0, width, page, default, default)], []));
            builder.Add(new("d", [new(0, 1, page + 1, default, default)], []));
            builder.Finish();
            var chunks = builder.Take();
            return chunks[0].Text == "abc" && chunks[^1].Text == "d" && chunks[^1].Citations.Single().Start == 0
                && chunks[^1].FirstPage == page + 1 && chunks[^1].LastPage == page + 1;
        });

    /// <summary>Splitting a long word gives exact overlap at every boundary and no extra paragraph separators.</summary>
    [Test]
    public void OverlappingSlicesReconstructTheSource() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte, Gen.Byte).Sample(static (bytes, width, depth) =>
        {
            var size = width + 1;
            var overlap = Math.Min(width / OverlapDivisor, depth);
            var text = Convert.ToHexString(bytes);
            var options = PdfChunkOptions.Default with { MaximumCharacters = size, OverlapCharacters = overlap };
            var builder = new ChunkBuilder(options);
            builder.Add(new(text, [new(0, text.Length, 0, default, default)], []));
            builder.Finish();
            var chunks = builder.Take();
            var at = 0;
            for (var i = 0; i < chunks.Count; i++)
            {
                var chunk = chunks[i];
                var length = Math.Min(size, text.Length - at);
                if (chunk.Index != i || !chunk.Text.AsSpan().SequenceEqual(text.AsSpan(at, length))
                    || chunk.Citations.Any(item => item.Start < 0 || item.Length <= 0 || item.Start + item.Length > length)
                    || chunk.Citations.Sum(static item => item.Length) != length)
                {
                    return false;
                }

                at += length - (i == chunks.Count - 1 ? 0 : overlap);
            }

            return at == text.Length && builder.Take().Count == 0;
        });
}
