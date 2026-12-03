// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>Something composing a document could not do as asked, in a form a program can check.</summary>
/// <param name="Issue">What the note is about.</param>
/// <param name="Severity">How serious it is.</param>
/// <param name="Message">The note in plain words.</param>
[DebuggerDisplay("PdfComposeDiagnostic: {Severity} {Issue} {Message}")]
public sealed record PdfComposeDiagnostic(PdfComposeIssue Issue, PdfComposeSeverity Severity, string Message)
{
    /// <summary>Gets the <see cref="PdfBlock.Id"/> of the block the note is about, or <see langword="null"/> when it has none.</summary>
    public string? BlockId { get; init; }

    /// <summary>Gets the page the note is about, counted from 1 among the composed pages, or zero when it is about no one page.</summary>
    public int PageNumber { get; init; }
}
