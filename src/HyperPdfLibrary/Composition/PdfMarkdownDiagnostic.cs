// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>A note about Markdown that was converted differently from what it asks.</summary>
/// <param name="Issue">What the note is about.</param>
/// <param name="Line">The line of the Markdown it is about, counted from 1.</param>
/// <param name="Message">What happened, in words.</param>
[DebuggerDisplay("PdfMarkdownDiagnostic: {Issue} at line {Line}")]
public sealed record PdfMarkdownDiagnostic(PdfMarkdownIssue Issue, int Line, string Message);
