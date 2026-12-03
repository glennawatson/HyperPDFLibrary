// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Converts Markdown into composition blocks: headings with bookmarks for the outline and <c>#</c> links, paragraphs with
/// emphasis, strong, strikethrough, code spans, links, images and footnotes, bullet and numbered lists that nest, block quotes,
/// fenced and indented code, pipe tables and thematic breaks. It is a CommonMark subset with the common GitHub extensions, not a
/// full CommonMark or Pandoc implementation, and it never runs an outside program, reads a file or uses the network.
/// </summary>
public static class PdfMarkdown
{
    /// <summary>Converts Markdown into blocks.</summary>
    /// <param name="markdown">The Markdown.</param>
    /// <param name="options">How to convert it, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the conversion between blocks.</param>
    /// <returns>The blocks and a note for everything converted differently from what it asks.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="markdown"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static PdfMarkdownResult Convert(string markdown, PdfMarkdownOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var parser = new MarkdownParser(options ?? PdfMarkdownOptions.Default, cancellationToken);
        var blocks = parser.Parse(markdown);
        return new(blocks, parser.Diagnostics);
    }
}
