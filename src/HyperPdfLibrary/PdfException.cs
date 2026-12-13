// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary;

/// <summary>Thrown when a document cannot be opened.</summary>
[DebuggerDisplay("PdfException: {Error} {Message}")]
public sealed class PdfException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="PdfException"/> class.</summary>
    public PdfException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PdfException"/> class.</summary>
    /// <param name="message">The message.</param>
    public PdfException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PdfException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public PdfException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PdfException"/> class.</summary>
    /// <param name="error">Why the document could not be opened.</param>
    /// <param name="message">The message.</param>
    public PdfException(PdfError error, string message)
        : base(message) => Error = error;

    /// <summary>Initializes a new instance of the <see cref="PdfException"/> class for a document whose security handler is not supported.</summary>
    /// <param name="error">Why the document could not be opened.</param>
    /// <param name="message">The message.</param>
    /// <param name="securityHandler">The name the document's encryption dictionary gives its security handler, such as <c>EBX_HANDLER</c>.</param>
    public PdfException(PdfError error, string message, string? securityHandler)
        : this(error, message) => SecurityHandler = securityHandler;

    /// <summary>Gets why the document could not be opened.</summary>
    public PdfError Error { get; }

    /// <summary>
    /// Gets the name the document's encryption dictionary gives its security handler (its <c>/Filter</c>) when the document
    /// could not be opened because that handler is not supported, or <see langword="null"/> otherwise. An app can use it to
    /// tell a reader which kind of protection the file uses.
    /// </summary>
    public string? SecurityHandler { get; }
}
