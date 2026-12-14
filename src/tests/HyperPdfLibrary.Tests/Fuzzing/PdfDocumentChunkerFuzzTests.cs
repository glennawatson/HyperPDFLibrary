// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Export;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the boundaries and source locations of chunks produced from composed text, links and tables.</summary>
public sealed class PdfDocumentChunkerFuzzTests
{
    /// <summary>Smallest chunk in the sampled size range.</summary>
    private const int Minimum = 18;

    /// <summary>An overlap shorter than half the smallest allowed chunk.</summary>
    private const int Overlap = 8;

    /// <summary>Largest chunk in the sampled size range.</summary>
    private const int Maximum = 96;

    /// <summary>How many documents to read both ways.</summary>
    private const int Samples = 12;

    /// <summary>Async and sync readers agree, citations index the chunk text, and no chunk exceeds its chosen size.</summary>
    /// <param name="cancellationToken">Cancels document reading.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task ChunksHaveStableTextAndOffsets(CancellationToken cancellationToken) =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Int[Minimum, Maximum], Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(
            async (size, tagged, artifacts) =>
            {
                using var document = SemanticExportDocument.Create(tagged, $"Fruit{size}", cancellationToken);
                var options = PdfChunkOptions.Default with { MaximumCharacters = size, OverlapCharacters = Overlap, IncludeArtifacts = artifacts, BreakAtHeadings = tagged };
                var expected = PdfDocumentChunker.Chunk(document, options, cancellationToken).ToArray();
                var index = 0;
                await foreach (var chunk in PdfDocumentChunker.ChunkAsync(document, static (_, _) => ValueTask.FromResult<IReadOnlyList<PdfOcrWord>?>(null), options, cancellationToken))
                {
                    await Assert.That(chunk.Index).IsEqualTo(index);
                    await Assert.That(chunk.Text).IsEqualTo(expected[index].Text);
                    await Assert.That(chunk.Text.Length).IsLessThanOrEqualTo(size);
                    await Assert.That(chunk.FirstPage).IsGreaterThanOrEqualTo(0);
                    await Assert.That(chunk.LastPage).IsLessThan(document.PageCount);
                    await Assert.That(chunk.Citations.All(citation => citation.Start >= 0 && citation.Length > 0 && citation.Start + citation.Length <= chunk.Text.Length)).IsTrue();
                    index++;
                }

                await Assert.That(index).IsEqualTo(expected.Length);
                await Assert.That(index).IsGreaterThan(0);
            },
            iter: Samples);
}
