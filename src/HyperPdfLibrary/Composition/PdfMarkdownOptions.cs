// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>How <see cref="PdfMarkdown.Convert(string, PdfMarkdownOptions?, CancellationToken)"/> maps Markdown onto composition blocks.</summary>
[DebuggerDisplay("PdfMarkdownOptions")]
public sealed record PdfMarkdownOptions
{
    /// <summary>The default deepest nesting of lists and quotes.</summary>
    private const int DefaultNesting = 16;

    /// <summary>The default most columns of a table.</summary>
    private const int DefaultTableColumns = 256;

    /// <summary>The default most empty cells filled in.</summary>
    private const int DefaultEmptyTableCells = 10_000;

    /// <summary>The default most characters copied by repeats.</summary>
    private const int DefaultRepeatedCharacters = 1 << 20;

    /// <summary>The default grey behind code blocks.</summary>
    private const float CodeGray = 0.95F;

    /// <summary>The default space between a code block's shading and its text.</summary>
    private const float CodePadding = 4F;

    /// <summary>Gets the options with the defaults.</summary>
    public static PdfMarkdownOptions Default { get; } = new();

    /// <summary>
    /// Gets what supplies the images the Markdown names, or <see langword="null"/> for none, in which case every image is shown
    /// as its alternative text. It is the only way an image is loaded: the converter never reads a file or the network itself.
    /// Return <see langword="null"/> for an image that cannot be supplied.
    /// </summary>
    public Func<PdfMarkdownImageRequest, PdfInline?>? ResolveImage { get; init; }

    /// <summary>
    /// Gets a value indicating whether images at remote addresses, such as <c>https:</c> or <c>data:</c> ones, are passed to
    /// <see cref="ResolveImage"/>. They are refused by default.
    /// </summary>
    public bool AllowRemoteImages { get; init; }

    /// <summary>
    /// Gets a value indicating whether raw HTML is dropped instead of shown as text. HTML is never interpreted; either way a note
    /// is given.
    /// </summary>
    public bool OmitRawHtml { get; init; }

    /// <summary>Gets the font family of code spans and code blocks, or <see langword="null"/> to keep the paragraph's.</summary>
    public PdfFontFamily? CodeFamily { get; init; }

    /// <summary>Gets the style of code blocks, or <see langword="null"/> for the paragraph style.</summary>
    public string? CodeBlockStyle { get; init; }

    /// <summary>Gets the colour behind code blocks, or <see langword="null"/> for none.</summary>
    public PdfCanvasColor? CodeBlockShading { get; init; } = PdfCanvasColor.Gray(CodeGray);

    /// <summary>Gets the space between a code block's shading and its text.</summary>
    public PdfInsets CodeBlockPadding { get; init; } = PdfInsets.Uniform(CodePadding);

    /// <summary>Gets the style of the paragraphs of block quotes.</summary>
    public string QuoteStyle { get; init; } = PdfStyleNames.Quote;

    /// <summary>Gets the style of each heading level, from 1 to 6; the default is the style sheet's heading styles.</summary>
    public Func<int, string> HeadingStyle { get; init; } = PdfStyleNames.GetHeading;

    /// <summary>Gets the deepest lists and quotes may nest.</summary>
    public int MaximumNesting { get; init; } = DefaultNesting;

    /// <summary>Gets the most columns a table may have; a wider delimiter row is read as text. The default is 256.</summary>
    public int MaximumTableColumns { get; init; } = DefaultTableColumns;

    /// <summary>Gets the most empty cells that short table rows are filled with, in one document; the default is 10,000.</summary>
    public int MaximumEmptyTableCells { get; init; } = DefaultEmptyTableCells;

    /// <summary>
    /// Gets the most characters that repeated link references and footnotes copy, in one document; the default is 1,048,576.
    /// A short reference can stand for a long address or note, so raise it only for Markdown you trust.
    /// </summary>
    public int MaximumRepeatedCharacters { get; init; } = DefaultRepeatedCharacters;
}
