// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Export;

/// <summary>
/// Reads a document's pages one at a time, keeping the page before and reading the page after, so furniture that repeats from
/// page to page is found without holding the whole document.
/// </summary>
[DebuggerDisplay("PageWindow: page {_index}")]
internal sealed class PageWindow
{
    /// <summary>The document.</summary>
    private readonly PdfDocument _document;

    /// <summary>The options.</summary>
    private readonly PdfSemanticExportOptions _options;

    /// <summary>Reads a page.</summary>
    private readonly Func<PdfDocument, int, CancellationToken, PdfSemanticPage> _read;

    /// <summary>The page after the current one.</summary>
    private PdfSemanticPage? _next;

    /// <summary>The current page's index.</summary>
    private int _index = -1;

    /// <summary>Initializes a new instance of the <see cref="PageWindow"/> class.</summary>
    /// <param name="document">The document.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="read">Reads a page.</param>
    internal PageWindow(PdfDocument document, PdfSemanticExportOptions? options, Func<PdfDocument, int, CancellationToken, PdfSemanticPage> read)
        : this(document, options) => _read = read;

    /// <summary>Initializes a new instance of the <see cref="PageWindow"/> class that reads pages with <see cref="PdfReadingStructure"/>.</summary>
    /// <param name="document">The document.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    internal PageWindow(PdfDocument document, PdfSemanticExportOptions? options)
    {
        _document = document;
        _read = PdfReadingStructure.Read;
        _options = options ?? PdfSemanticExportOptions.Default;
        Context = SemanticContext.Of(_options);
    }

    /// <summary>Gets the current page.</summary>
    internal PdfSemanticPage Current { get => Required.Value(field); private set; }

    /// <summary>Gets what the writers write for the current page.</summary>
    internal SemanticContext Context { get; private set; }

    /// <summary>Moves to the next page.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns><see langword="true"/> when there is a page.</returns>
    internal bool MoveNext(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _index++;
        if (_index >= _document.PageCount)
        {
            return false;
        }

        var current = _next ?? _read(_document, _index, cancellationToken);
        Move(current, _index + 1 < _document.PageCount ? _read(_document, _index + 1, cancellationToken) : null);
        return true;
    }

    /// <summary>Moves to the next page, asking the recogniser for the words of pages that draw only images.</summary>
    /// <param name="recogniser">The host's text recogniser.</param>
    /// <param name="cancellationToken">Cancels reading and recognition.</param>
    /// <returns><see langword="true"/> when there is a page.</returns>
    internal async ValueTask<bool> MoveNextAsync(PdfPageRecogniser recogniser, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _index++;
        if (_index >= _document.PageCount)
        {
            return false;
        }

        var current = _next ?? await PdfReadingStructure.ReadAsync(_document, _index, recogniser, cancellationToken).ConfigureAwait(false);
        var next = _index + 1 < _document.PageCount ? await PdfReadingStructure.ReadAsync(_document, _index + 1, recogniser, cancellationToken).ConfigureAwait(false) : null;
        Move(current, next);
        return true;
    }

    /// <summary>Makes the read page current.</summary>
    /// <param name="current">The page at the new index.</param>
    /// <param name="next">The page after it, or <see langword="null"/> at the end.</param>
    private void Move(PdfSemanticPage current, PdfSemanticPage? next)
    {
        var previous = _index == 0 ? null : Current;
        Current = current;
        _next = next;
        Context = new(_options, SemanticFurniture.Find(Current, previous, _next));
    }
}
