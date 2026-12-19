// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Composes generated documents and exports each of them every way.</summary>
public sealed class ExportDocumentFuzzTests
{
    /// <summary>The longest tape a document is built from.</summary>
    private const int TapeLength = 3000;

    /// <summary>The longest tape the export choices come from.</summary>
    private const int Decisions = 16;

    /// <summary>The number of documents.</summary>
    private const int Samples = 300;

    /// <summary>The chunk sizes.</summary>
    private static readonly int[] Maximums = [2000, 80, 200];

    /// <summary>The overlaps, each smaller than every size.</summary>
    private static readonly int[] Overlaps = [0, 10, 30];

    /// <summary>A composed document exports as text, HTML, Markdown, JSON, chunks, tables, fonts and pictures.</summary>
    /// <param name="cancellationToken">Cancels composition and export.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task AComposedDocumentExportsEveryWay(CancellationToken cancellationToken) =>
        Gen.Select(Choices.Tape(TapeLength), Choices.Tape(Decisions)).SampleAsync(
            async (content, export) =>
            {
                var choices = new Choices(export);
                var semantic = new PdfSemanticExportOptions { IncludeArtifacts = choices.Flag(), IncludePageAnchors = choices.Flag(), IncludeGeometry = choices.Flag() };
                var chunking = new PdfChunkOptions
                {
                    MaximumCharacters = choices.Pick(Maximums),
                    OverlapCharacters = choices.Pick(Overlaps),
                    BreakAtHeadings = choices.Flag(),
                    IncludeArtifacts = choices.Flag(),
                };
                var tables = new PdfTableReadOptions { JoinAcrossPages = choices.Flag(), UseTags = !choices.Uncommon() };
                var stop = choices.Uncommon();
                var (creator, composition, options) = RandomComposition.Create(content);
                if (!await TryComposeAsync(creator, composition, options, cancellationToken))
                {
                    return true;
                }

                if (!TryWrite(creator, out var file))
                {
                    return true;
                }

                using var document = PdfDocumentReader.Open(file, null);
                await ExportTextAsync(document, semantic, cancellationToken);
                var json = await ExportJsonAsync(document, semantic, cancellationToken);
                var chunks = PdfDocumentChunker.Chunk(document, stop ? null : chunking, cancellationToken).Count();
                var recognised = await CountRecognisedChunksAsync(document, chunking, stop, cancellationToken);
                var read = PdfTableReader.Read(document, tables, cancellationToken);
                var files = await ExtractAsync(document, stop, cancellationToken);
                return json && chunks >= 0 && recognised >= 0 && read is not null && files >= 0;
            },
            iter: Samples);

    /// <summary>Writes a generated document, unless it would be larger than the writer can hold, which is a refusal.</summary>
    /// <param name="creator">The document.</param>
    /// <param name="file">Receives the file.</param>
    /// <returns><see langword="true"/> when it was written.</returns>
    private static bool TryWrite(PdfDocumentCreator creator, out byte[] file)
    {
        try
        {
            file = creator.ToArray();
            return true;
        }
        catch (PdfException error) when (error.InnerException is InvalidDataException)
        {
            file = [];
            return false;
        }
    }

    /// <summary>Composes a generated document, unless layout refuses it.</summary>
    /// <param name="creator">The document.</param>
    /// <param name="composition">The composition.</param>
    /// <param name="options">The layout options.</param>
    /// <param name="cancellationToken">Cancels layout.</param>
    /// <returns><see langword="true"/> when it was composed.</returns>
    private static async Task<bool> TryComposeAsync(PdfDocumentCreator creator, PdfComposition composition, PdfComposeOptions options, CancellationToken cancellationToken)
    {
        try
        {
            _ = await PdfComposer.ComposeAsync(creator, composition, options with { Strict = false }, cancellationToken);
            return true;
        }
        catch (InvalidOperationException error) when (RandomComposition.IsRefusal(error))
        {
            return false;
        }
    }

    /// <summary>Writes the HTML and Markdown of the document, from its tags and from its text.</summary>
    /// <param name="document">The document.</param>
    /// <param name="options">What the export keeps.</param>
    /// <param name="cancellationToken">Cancels export.</param>
    /// <returns>The task.</returns>
    private static async Task ExportTextAsync(PdfDocument document, PdfSemanticExportOptions options, CancellationToken cancellationToken)
    {
        await using var html = new StringWriter();
        await PdfSemanticExport.WriteHtmlAsync(document, html, options, cancellationToken);
        await using var markdown = new StringWriter();
        await PdfSemanticExport.WriteMarkdownAsync(document, markdown, options, cancellationToken);
        await using var plainHtml = new StringWriter();
        await PdfTextExport.WriteHtmlAsync(document, plainHtml, cancellationToken);
        await using var plainMarkdown = new StringWriter();
        await PdfTextExport.WriteMarkdownAsync(document, plainMarkdown, cancellationToken);
    }

    /// <summary>Writes the JSON of the document and reads it back.</summary>
    /// <param name="document">The document.</param>
    /// <param name="options">What the export keeps.</param>
    /// <param name="cancellationToken">Cancels export.</param>
    /// <returns><see langword="true"/> when the JSON is well formed.</returns>
    private static async Task<bool> ExportJsonAsync(PdfDocument document, PdfSemanticExportOptions options, CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream();
        await PdfSemanticExport.WriteJsonAsync(document, stream, options, cancellationToken);
        using var parsed = JsonDocument.Parse(stream.ToArray());
        return parsed.RootElement.ValueKind != JsonValueKind.Undefined;
    }

    /// <summary>Chunks the document with a recogniser that finds nothing, stopping at the first chunk when asked.</summary>
    /// <param name="document">The document.</param>
    /// <param name="options">The chunk sizes.</param>
    /// <param name="stop">Whether to stop early.</param>
    /// <param name="cancellationToken">Cancels chunking.</param>
    /// <returns>The number of chunks taken.</returns>
    private static async Task<int> CountRecognisedChunksAsync(PdfDocument document, PdfChunkOptions options, bool stop, CancellationToken cancellationToken)
    {
        using var second = new CancellationTokenSource();
        var count = 0;
        await foreach (var chunk in PdfDocumentChunker.ChunkAsync(document, static (_, _) => new(default(IReadOnlyList<PdfOcrWord>)), options, cancellationToken)
            .WithCancellation(stop ? second.Token : CancellationToken.None))
        {
            count++;
            if (stop)
            {
                break;
            }
        }

        return count;
    }

    /// <summary>Takes the fonts and pictures out of the document, stopping at the first when asked.</summary>
    /// <param name="document">The document.</param>
    /// <param name="stop">Whether to stop early.</param>
    /// <param name="cancellationToken">Cancels extraction.</param>
    /// <returns>The number of files taken.</returns>
    private static async Task<int> ExtractAsync(PdfDocument document, bool stop, CancellationToken cancellationToken)
    {
        // A second token that can be cancelled makes each walk watch both.
        using var second = new CancellationTokenSource();
        var other = stop ? second.Token : CancellationToken.None;
        var count = 0;
        await foreach (var file in PdfFontExtraction.GetFontsAsync(document, cancellationToken).WithCancellation(other))
        {
            count += file.Data.Length > 0 ? 1 : 0;
            if (stop)
            {
                break;
            }
        }

        await foreach (var file in PdfImageExtraction.GetImagesAsync(document, cancellationToken).WithCancellation(other))
        {
            count += file.Data.Length > 0 ? 1 : 0;
            if (stop)
            {
                break;
            }
        }

        return count;
    }
}
