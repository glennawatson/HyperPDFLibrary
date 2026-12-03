// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Export;

/// <summary>Checks splitting documents into source-mapped chunks.</summary>
public sealed class PdfDocumentChunkerTests
{
    /// <summary>The height of the test pages.</summary>
    private const float PageHeight = 260F;

    /// <summary>The number of words in the long paragraph, enough to run over a page end.</summary>
    private const int LongWords = 150;

    /// <summary>The number of short paragraphs in the size test.</summary>
    private const int ShortParagraphs = 24;

    /// <summary>The largest chunk in the size test.</summary>
    private const int SmallChunk = 300;

    /// <summary>The overlap in the size test.</summary>
    private const int SmallOverlap = 60;

    /// <summary>A chunk size that holds the whole test document.</summary>
    private const int LargeChunk = 100_000;

    /// <summary>The first heading of the heading test.</summary>
    private const string Guide = "Guide";

    /// <summary>The number of words after each short paragraph's label.</summary>
    private const int SentenceWords = 12;

    /// <summary>How much of a chunk's end the overlap test looks for in the next chunk.</summary>
    private const int TailLength = 20;

    /// <summary>The number of sections in the heading test.</summary>
    private const int SectionCount = 3;

    /// <summary>Half the small chunk, too much overlap.</summary>
    private const int HalfSmallChunk = SmallChunk / 2;

    /// <summary>The level of a second-level heading.</summary>
    private const int SecondLevel = 2;

    /// <summary>A paragraph that runs over a page end under a heading is one chunk citing both pages exactly.</summary>
    /// <param name="tagged">Whether the document has a structure tree.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ParagraphOverPageEndIsOneChunk(bool tagged)
    {
        var chunks = await ChunkAsync(tagged, new() { MaximumCharacters = LargeChunk }, Heading("Introduction", 1), PdfParagraph.Of(Words(LongWords)));

        var chunk = chunks.Single();
        await Assert.That(chunk.Headings).IsEquivalentTo(["Introduction"]);
        await Assert.That(chunk.FirstPage).IsEqualTo(0);
        await Assert.That(chunk.LastPage).IsGreaterThan(0);
        await Assert.That(chunk.Text).StartsWith("word000 word001");
        await Assert.That(chunk.Text).EndsWith($"word{LongWords - 1:D3}");
        await Assert.That(chunk.Text).DoesNotContain("\n");
        var second = chunk.Citations[^1];
        await Assert.That(second.PageIndex).IsEqualTo(chunk.LastPage);
        await Assert.That(chunk.Text[second.Start..(second.Start + second.Length)]).EndsWith($"word{LongWords - 1:D3}");
        await Assert.That(second.Bounds.Height).IsGreaterThan(0F);
        var origin = tagged ? PdfNodeOrigin.Tagged : PdfNodeOrigin.Inferred;
        await Assert.That(chunk.Citations.All(c => c.Origin == origin)).IsTrue();
    }

    /// <summary>Chunks stay within the size, overlap within a section, and come out the same every time.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ChunksAreBoundedOverlappingAndDeterministic()
    {
        var options = new PdfChunkOptions { MaximumCharacters = SmallChunk, OverlapCharacters = SmallOverlap };
        var blocks = Enumerable.Range(0, ShortParagraphs).Select(static i => (PdfBlock)PdfParagraph.Of($"Paragraph {i}. {Words(SentenceWords)}.")).ToArray();

        var first = await ChunkAsync(true, options, blocks);
        var second = await ChunkAsync(true, options, blocks);

        await Assert.That(first.Count).IsGreaterThan(SecondLevel);
        await Assert.That(first.TrueForAll(static c => c.Text.Length <= SmallChunk)).IsTrue();
        await Assert.That(first.Select(static c => c.Text)).IsEquivalentTo(second.Select(static c => c.Text));
        var tail = first[0].Text[^TailLength..];
        await Assert.That(first[1].Text).Contains(tail);
        await Assert.That(first.Select(static c => c.Index)).IsEquivalentTo(Enumerable.Range(0, first.Count));
    }

    /// <summary>Headings break chunks and nest, so a chunk names the headings it is under.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HeadingsBreakAndNest()
    {
        var chunks = await ChunkAsync(
            true,
            null,
            Heading(Guide, 1),
            PdfParagraph.Of("Opening text."),
            Heading("Setup", SecondLevel),
            PdfParagraph.Of("Setup text."),
            Heading("Usage", SecondLevel),
            PdfParagraph.Of("Usage text."));

        await Assert.That(chunks.Count).IsEqualTo(SectionCount);
        await Assert.That(chunks[0].Headings).IsEquivalentTo([Guide]);
        await Assert.That(chunks[1].Headings).IsEquivalentTo([Guide, "Setup"]);
        await Assert.That(chunks[2].Headings).IsEquivalentTo([Guide, "Usage"]);
        await Assert.That(chunks[2].Text).IsEqualTo("Usage text.");
    }

    /// <summary>Links in a chunk are listed with their addresses.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LinksAreListed()
    {
        var paragraph = new PdfParagraph([new PdfRun("Read "), PdfHyperlink.To(PdfLinkTarget.ToUri("https://example.com/"), "the guide"), new PdfRun(".")]);

        var chunk = (await ChunkAsync(true, null, paragraph)).Single();

        await Assert.That(chunk.Links.Single()).IsEqualTo(new("the guide", "https://example.com/"));
    }

    /// <summary>Options that cannot work are refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BadOptionsAreRefused()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(true, PdfParagraph.Of("x")), null);

        await Assert.That(() => PdfDocumentChunker.Chunk(document, new() { MaximumCharacters = 0 }, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        var tooMuchOverlap = new PdfChunkOptions { MaximumCharacters = SmallChunk, OverlapCharacters = HalfSmallChunk };
        await Assert.That(() => PdfDocumentChunker.Chunk(document, tooMuchOverlap, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>A cancelled token stops chunking.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CancellationStopsChunking()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(true, PdfParagraph.Of("x")), null);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.That(() => PdfDocumentChunker.Chunk(document, null, source.Token).ToList()).Throws<OperationCanceledException>();
    }

    /// <summary>Makes a heading.</summary>
    /// <param name="text">The text.</param>
    /// <param name="level">The level.</param>
    /// <returns>The heading.</returns>
    private static PdfParagraph Heading(string text, int level) => new([new PdfRun(text)]) { Style = PdfStyleNames.GetHeading(level) };

    /// <summary>Makes text of numbered words.</summary>
    /// <param name="count">The number of words.</param>
    /// <returns>The text.</returns>
    private static string Words(int count) => string.Join(' ', Enumerable.Range(0, count).Select(static i => $"word{i:D3}"));

    /// <summary>Composes blocks and chunks the document.</summary>
    /// <param name="tagged">Whether the document has a structure tree.</param>
    /// <param name="options">The options.</param>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The chunks.</returns>
    private static async Task<List<PdfTextChunk>> ChunkAsync(bool tagged, PdfChunkOptions? options, params PdfBlock[] blocks)
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(tagged, blocks), null);
        return [.. PdfDocumentChunker.Chunk(document, options, CancellationToken.None)];
    }

    /// <summary>Composes blocks.</summary>
    /// <param name="tagged">Whether the document has a structure tree.</param>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The file.</returns>
    private static async Task<byte[]> CreateAsync(bool tagged, params PdfBlock[] blocks)
    {
        var creator = CompositionKit.CreateCreator(tagged);
        var (pdf, _) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, PageHeight, blocks), null);
        return pdf;
    }
}
