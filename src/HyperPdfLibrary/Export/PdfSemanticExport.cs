// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>
/// Exports a document's reading structure, tagged or inferred, as Markdown, semantic HTML or a versioned JSON model. Headings,
/// nested lists, tables with merged cells, links, figure descriptions and page anchors are kept; page furniture is left out
/// unless asked for. Text and addresses are escaped, and links with schemes such as <c>javascript:</c> are written as text.
/// </summary>
public static class PdfSemanticExport
{
    /// <summary>Gets the version of the JSON model <see cref="WriteJsonAsync"/> writes.</summary>
    public static int JsonVersion => SemanticJsonWriter.Version;

    /// <summary>Writes a page's reading structure as Markdown.</summary>
    /// <param name="page">The page, from <see cref="PdfReadingStructure"/>.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The Markdown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public static string ToMarkdown(PdfSemanticPage page, PdfSemanticExportOptions? options)
    {
        ArgumentNullException.ThrowIfNull(page);
        var output = new StringBuilder();
        SemanticMarkdownWriter.WritePage(page, SemanticContext.Of(options), output);
        return output.ToString();
    }

    /// <summary>Writes a page's reading structure as a semantic HTML <c>section</c>.</summary>
    /// <param name="page">The page, from <see cref="PdfReadingStructure"/>.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The HTML.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public static string ToHtml(PdfSemanticPage page, PdfSemanticExportOptions? options)
    {
        ArgumentNullException.ThrowIfNull(page);
        var output = new StringBuilder();
        SemanticHtmlWriter.WritePage(page, SemanticContext.Of(options), output);
        return output.ToString();
    }

    /// <summary>Writes every page as Markdown, a page at a time.</summary>
    /// <param name="document">The document.</param>
    /// <param name="output">Receives the Markdown.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the export between pages and while a page is read.</param>
    /// <returns>A task that completes when every page is written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static async Task WriteMarkdownAsync(PdfDocument document, TextWriter output, PdfSemanticExportOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(output);
        var pages = new PageWindow(document, options, PdfReadingStructure.Read);
        while (pages.MoveNext(cancellationToken))
        {
            var text = new StringBuilder();
            SemanticMarkdownWriter.WritePage(pages.Current, pages.Context, text);
            await output.WriteAsync(text, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Writes every page as an HTML document, a page at a time, each page in its own <c>section</c>.</summary>
    /// <param name="document">The document.</param>
    /// <param name="output">Receives the HTML.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the export between pages and while a page is read.</param>
    /// <returns>A task that completes when every page is written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static async Task WriteHtmlAsync(PdfDocument document, TextWriter output, PdfSemanticExportOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(output);
        await output.WriteAsync("<!DOCTYPE html>\n<html>\n<head><meta charset=\"utf-8\"></head>\n<body>\n".AsMemory(), cancellationToken).ConfigureAwait(false);
        var pages = new PageWindow(document, options, PdfReadingStructure.Read);
        while (pages.MoveNext(cancellationToken))
        {
            var text = new StringBuilder();
            SemanticHtmlWriter.WritePage(pages.Current, pages.Context, text);
            await output.WriteAsync(text, cancellationToken).ConfigureAwait(false);
        }

        await output.WriteAsync("</body>\n</html>\n".AsMemory(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes every page as UTF-8 JSON, a page at a time: an object with the model's <c>version</c> and a <c>pages</c> array,
    /// each node giving its role, whether it came from tags, inference or text recognition, its text and its table position.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="output">Receives the JSON.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the export between pages and while a page is read.</param>
    /// <returns>A task that completes when every page is written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static async Task WriteJsonAsync(PdfDocument document, Stream output, PdfSemanticExportOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(output);
        var pages = new PageWindow(document, options, PdfReadingStructure.Read);
        await using var writer = new Utf8JsonWriter(output);
        writer.WriteStartObject();
        writer.WriteNumber("version"u8, SemanticJsonWriter.Version);
        writer.WriteStartArray("pages"u8);
        while (pages.MoveNext(cancellationToken))
        {
            SemanticJsonWriter.WritePage(writer, pages.Current, pages.Context);
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
