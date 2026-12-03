// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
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

    /// <summary>A chunk size smaller than a long paragraph.</summary>
    private const int TinyChunk = 100;

    /// <summary>The chunk size of the cut test, short enough for its unbroken text to fit on one line three times over.</summary>
    private const int CutChunk = 25;

    /// <summary>The overlap of the cut test.</summary>
    private const int CutOverlap = 5;

    /// <summary>The length of a numbered word.</summary>
    private const int WordLength = 7;

    /// <summary>The text under the first heading of the heading tests.</summary>
    private const string OpeningText = "Opening text.";

    /// <summary>The second heading of the heading tests.</summary>
    private const string SetupHeading = "Setup";

    /// <summary>The text under the second heading of the heading tests.</summary>
    private const string SetupText = "Setup text.";

    /// <summary>The number of paragraphs in the long document.</summary>
    private const int LargeParagraphs = 300;

    /// <summary>The number of words in each paragraph of the long document.</summary>
    private const int LargeParagraphWords = 20;

    /// <summary>Fewer pages than the long document has.</summary>
    private const int LargePages = 50;

    /// <summary>The word the recogniser finds on the scanned page.</summary>
    private const string ScannedText = "Recognised";

    /// <summary>The side of the scanned image in points and pixels.</summary>
    private const int ScanImageSize = 100;

    /// <summary>The grey level of the scanned image.</summary>
    private const byte ScanGray = 200;

    /// <summary>The left of the recognised word.</summary>
    private const float ScanLeft = 10F;

    /// <summary>The top of the recognised word.</summary>
    private const float ScanTop = 10F;

    /// <summary>The right of the recognised word.</summary>
    private const float ScanRight = 80F;

    /// <summary>The bottom of the recognised word.</summary>
    private const float ScanBottom = 24F;

    /// <summary>The recogniser's confidence.</summary>
    private const float ScanConfidence = 0.9F;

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
            PdfParagraph.Of(OpeningText),
            Heading(SetupHeading, SecondLevel),
            PdfParagraph.Of(SetupText),
            Heading("Usage", SecondLevel),
            PdfParagraph.Of("Usage text."));

        await Assert.That(chunks.Count).IsEqualTo(SectionCount);
        await Assert.That(chunks[0].Headings).IsEquivalentTo([Guide]);
        await Assert.That(chunks[1].Headings).IsEquivalentTo([Guide, SetupHeading]);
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

    /// <summary>A long document gives the same bounded chunks every time, with every paragraph in reading order.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LargeDocumentChunksAreBoundedOrderedAndDeterministic()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(false, LongDocument()), null);
        var options = new PdfChunkOptions { MaximumCharacters = SmallChunk, OverlapCharacters = SmallOverlap };

        List<PdfTextChunk> first = [.. PdfDocumentChunker.Chunk(document, options, CancellationToken.None)];
        List<PdfTextChunk> second = [.. PdfDocumentChunker.Chunk(document, options, CancellationToken.None)];

        await Assert.That(document.PageCount).IsGreaterThan(LargePages);
        await Assert.That(first.TrueForAll(static c => c.Text.Length <= SmallChunk)).IsTrue();
        await Assert.That(first.Select(static c => c.Text)).IsEquivalentTo(second.Select(static c => c.Text));
        await Assert.That(first.SelectMany(static c => c.Citations)).IsEquivalentTo(second.SelectMany(static c => c.Citations));
        var firstChunkOf = Enumerable.Range(0, LargeParagraphs).Select(i => first.FindIndex(c => c.Text.Contains(Marker(i), StringComparison.Ordinal))).ToList();
        await Assert.That(firstChunkOf.TrueForAll(static c => c >= 0)).IsTrue();
        await Assert.That(firstChunkOf).IsOrderedBy(static c => c);
        await Assert.That(first[^1].LastPage).IsEqualTo(document.PageCount - 1);
    }

    /// <summary>Chunks come out while later pages are still unread, and cancelling between chunks stops the reading.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ChunksStreamAndStopWhenCancelled()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(false, LongDocument()), null);
        using var source = new CancellationTokenSource();
        var options = new PdfChunkOptions { MaximumCharacters = SmallChunk, OverlapCharacters = SmallOverlap };
        using var chunks = PdfDocumentChunker.Chunk(document, options, source.Token).GetEnumerator();

        await Assert.That(chunks.MoveNext()).IsTrue();
        await Assert.That(chunks.Current.LastPage).IsLessThan(SecondLevel);
        await source.CancelAsync();

        await Assert.That(() => DrainChunks(chunks)).Throws<OperationCanceledException>();
    }

    /// <summary>Recognised words from image-only pages are cited as recognised, and nothing is invented without a recogniser.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RecognisedPagesAreCitedAsRecognised()
    {
        using var document = PdfDocumentReader.Open(await CreateScannedAsync(), null);
        var recognised = new List<PdfTextChunk>();

        await foreach (var chunk in PdfDocumentChunker.ChunkAsync(document, RecogniseAsync, null, CancellationToken.None))
        {
            recognised.Add(chunk);
        }

        var plain = PdfDocumentChunker.Chunk(document, null, CancellationToken.None).ToList();
        var citations = recognised.SelectMany(static c => c.Citations).ToList();
        await Assert.That(citations.Single(static c => c.PageIndex == 0).Origin).IsEqualTo(PdfNodeOrigin.Inferred);
        await Assert.That(citations.Single(static c => c.PageIndex == 1).Origin).IsEqualTo(PdfNodeOrigin.Ocr);
        await Assert.That(string.Concat(recognised.Select(static c => c.Text))).Contains(ScannedText);
        await Assert.That(plain.SelectMany(static c => c.Citations).All(static c => c.PageIndex == 0)).IsTrue();
        await Assert.That(string.Concat(plain.Select(static c => c.Text))).DoesNotContain(ScannedText);
    }

    /// <summary>A recogniser is required.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ChunkAsyncNeedsARecogniser()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(true, PdfParagraph.Of("x")), null);

        await Assert.That(() => PdfDocumentChunker.ChunkAsync(document, null!, null, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>A paragraph longer than a chunk is split between words.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LongParagraphsSplitBetweenWords()
    {
        var chunks = await ChunkAsync(false, new() { MaximumCharacters = TinyChunk, OverlapCharacters = 0 }, PdfParagraph.Of(Words(LongWords)));

        await Assert.That(chunks.Count).IsGreaterThan(SectionCount);
        await Assert.That(chunks.TrueForAll(static c => c.Text.Length <= TinyChunk)).IsTrue();
        await Assert.That(chunks.SelectMany(static c => c.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries)).All(static w => w.Length == WordLength)).IsTrue();
    }

    /// <summary>Text with no spaces is cut at the size limit, and the overlap carries the end of the cut piece.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UnbrokenTextIsCutAtTheLimit()
    {
        var unbroken = new string('i', CutChunk * SectionCount);

        var chunks = await ChunkAsync(false, new() { MaximumCharacters = CutChunk, OverlapCharacters = CutOverlap }, PdfParagraph.Of(unbroken));

        await Assert.That(chunks[0].Text).IsEqualTo(unbroken[..CutChunk]);
        await Assert.That(chunks[1].Text).StartsWith(unbroken[..CutOverlap]);
    }

    /// <summary>Without breaks at headings, a chunk runs on under the next heading and keeps the headings it started under.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HeadingsWithoutBreaksKeepTheChunkOpen()
    {
        PdfBlock[] blocks = [Heading(Guide, 1), PdfParagraph.Of(OpeningText), Heading(SetupHeading, SecondLevel), PdfParagraph.Of(SetupText)];

        var chunk = (await ChunkAsync(true, new() { BreakAtHeadings = false }, blocks)).Single();

        await Assert.That(chunk.Headings).IsEquivalentTo([Guide]);
        await Assert.That(chunk.Text).Contains(OpeningText);
        await Assert.That(chunk.Text).Contains(SetupText);
    }

    /// <summary>A table's text is its rows, with cells split by tabs.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TablesAreChunkedAsRows()
    {
        var grid = new PdfGrid(
            [PdfGridColumn.Star(1F), PdfGridColumn.Star(1F)],
            [new([new([PdfParagraph.Of("Item")]), new([PdfParagraph.Of("Cost")])]), new([new([PdfParagraph.Of("Tea")]), new([PdfParagraph.Of("3")])])]) { HeaderRows = 1 };

        var chunk = (await ChunkAsync(true, null, grid)).Single();

        await Assert.That(chunk.Text).IsEqualTo("Item\tCost\nTea\t3");
    }

    /// <summary>Chunking with a recogniser over many pages gives the same chunks as without, and can be stopped early.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ChunkAsyncMatchesChunkOnTypedPages()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(false, LongDocument()), null);
        var options = new PdfChunkOptions { MaximumCharacters = SmallChunk, OverlapCharacters = SmallOverlap };
        var chunks = new List<PdfTextChunk>();

        await foreach (var chunk in PdfDocumentChunker.ChunkAsync(document, RecogniseAsync, options, CancellationToken.None))
        {
            chunks.Add(chunk);
        }

        await using (var early = PdfDocumentChunker.ChunkAsync(document, RecogniseAsync, options, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await early.MoveNextAsync()).IsTrue();
            await Assert.That(early.Current.Index).IsEqualTo(0);
        }

        var plain = PdfDocumentChunker.Chunk(document, options, CancellationToken.None).Select(static c => c.Text).ToList();
        await Assert.That(chunks.Select(static c => c.Text)).IsEquivalentTo(plain);
    }

    /// <summary>A paragraph with no text at a page end is not joined to the next page's first paragraph.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EmptyParagraphsAtPageEndsAreNotContinued()
    {
        var creator = new PdfDocumentCreator(new() { Title = "Pictures", Language = "en", Tagged = true });
        var tags = creator.Tags!;
        var font = creator.AddBuiltInFont(AppearanceFont.Helvetica);
        var pixels = new byte[ScanImageSize * ScanImageSize];
        Array.Fill(pixels, ScanGray);
        var image = creator.AddRaster(new(PdfRasterFormat.Gray8, ScanImageSize, ScanImageSize, pixels), PdfImageOptions.Default, CancellationToken.None);
        var figure = tags.AddElement(tags.AddElement(tags.Root, "P"), "Figure");
        var next = tags.AddElement(tags.Root, "P");
        using (var canvas = creator.BeginPage(PageHeight, PageHeight))
        {
            canvas.BeginContent(figure);
            canvas.DrawImage(image, ScanLeft, ScanLeft, ScanImageSize, ScanImageSize);
            canvas.EndContent();
            _ = canvas.Finish();
        }

        using (var canvas = creator.BeginPage(PageHeight, PageHeight))
        {
            canvas.BeginContent(next);
            canvas.DrawText(font, ScanBottom, ScanLeft, PageHeight - ScanImageSize, "Next words");
            canvas.EndContent();
            _ = canvas.Finish();
        }

        using var document = PdfDocumentReader.Open(creator.ToArray(), null);

        var chunks = PdfDocumentChunker.Chunk(document, null, CancellationToken.None).ToList();

        await Assert.That(chunks.Single().Text).IsEqualTo("Next words");
        await Assert.That(chunks.Single().FirstPage).IsEqualTo(1);
    }

    /// <summary>Chunking with a recogniser takes a second token when enumerated, and finishes cleanly with both.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ChunkAsyncTakesAnEnumerationToken()
    {
        using var document = PdfDocumentReader.Open(await CreateAsync(true, PdfParagraph.Of("Only words.")), null);
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        var chunks = new List<PdfTextChunk>();

        await foreach (var chunk in PdfDocumentChunker.ChunkAsync(document, RecogniseAsync, null, first.Token).WithCancellation(second.Token))
        {
            chunks.Add(chunk);
        }

        await Assert.That(chunks.Single().Text).IsEqualTo("Only words.");
    }

    /// <summary>A chunk with no citations has no pages.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ChunksWithoutCitationsHaveNoPages()
    {
        var chunk = new PdfTextChunk(0, string.Empty, [], [], []);

        await Assert.That(chunk.FirstPage).IsEqualTo(-1);
        await Assert.That(chunk.LastPage).IsEqualTo(-1);
    }

    /// <summary>Reads the remaining chunks.</summary>
    /// <param name="chunks">The chunks.</param>
    /// <returns>The number read.</returns>
    private static int DrainChunks(IEnumerator<PdfTextChunk> chunks)
    {
        var count = 0;
        while (chunks.MoveNext())
        {
            count++;
        }

        return count;
    }

    /// <summary>Makes a long run of numbered paragraphs.</summary>
    /// <returns>The paragraphs.</returns>
    private static PdfBlock[] LongDocument() =>
        [.. Enumerable.Range(0, LargeParagraphs).Select(static i => (PdfBlock)PdfParagraph.Of($"{Marker(i)} {Words(LargeParagraphWords)}."))];

    /// <summary>Makes the label that starts a numbered paragraph.</summary>
    /// <param name="index">The paragraph number.</param>
    /// <returns>The label.</returns>
    private static string Marker(int index) => $"Paragraph{index:D3}.";

    /// <summary>Recognises the scanned page's words.</summary>
    /// <param name="pageIndex">The page.</param>
    /// <param name="cancellationToken">Cancels recognition.</param>
    /// <returns>The words.</returns>
    private static ValueTask<IReadOnlyList<PdfOcrWord>?> RecogniseAsync(int pageIndex, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<PdfOcrWord> words = [new(ScannedText, new(ScanLeft, ScanTop, ScanRight, ScanBottom), ScanConfidence)];
        return ValueTask.FromResult<IReadOnlyList<PdfOcrWord>?>(words);
    }

    /// <summary>Composes a typed page followed by a page holding only a grey image.</summary>
    /// <returns>The file.</returns>
    private static async Task<byte[]> CreateScannedAsync()
    {
        var creator = CompositionKit.CreateCreator(false);
        var pixels = new byte[ScanImageSize * ScanImageSize];
        Array.Fill(pixels, ScanGray);
        var image = PdfImageWriter.AddRaster(creator.Sink, new(PdfRasterFormat.Gray8, ScanImageSize, ScanImageSize, pixels));
        PdfBlock[] blocks = [PdfParagraph.Of("Typed text."), PdfPageBreak.Instance, new PdfImageBlock(image) { Width = ScanImageSize, Height = ScanImageSize }];
        var (pdf, _) = await CompositionKit.WriteAsync(creator, CompositionKit.Compose(creator, PageHeight, blocks), null);
        return pdf;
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
