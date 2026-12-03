// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Document;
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

    /// <summary>The page before the current one.</summary>
    private PdfSemanticPage? _previous;

    /// <summary>The page after the current one.</summary>
    private PdfSemanticPage? _next;

    /// <summary>The current page's index.</summary>
    private int _index = -1;

    /// <summary>Initializes a new instance of the <see cref="PageWindow"/> class.</summary>
    /// <param name="document">The document.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="read">Reads a page.</param>
    internal PageWindow(PdfDocument document, PdfSemanticExportOptions? options, Func<PdfDocument, int, CancellationToken, PdfSemanticPage> read)
    {
        _document = document;
        _read = read;
        _options = options ?? PdfSemanticExportOptions.Default;
        Context = SemanticContext.Of(_options);
    }

    /// <summary>Gets the current page.</summary>
    internal PdfSemanticPage Current { get; private set; } = null!;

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

        _previous = _index == 0 ? null : Current;
        Current = _next ?? _read(_document, _index, cancellationToken);
        _next = _index + 1 < _document.PageCount ? _read(_document, _index + 1, cancellationToken) : null;
        Context = new(_options, SemanticFurniture.Find(Current, _previous, _next));
        return true;
    }
}
