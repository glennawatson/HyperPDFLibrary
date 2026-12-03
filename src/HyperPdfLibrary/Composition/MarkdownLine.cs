// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>A line of Markdown, with tabs as four spaces and container markers such as <c>&gt;</c> removed.</summary>
/// <param name="Text">The text.</param>
/// <param name="Number">The line's number in the document, counted from 1.</param>
[DebuggerDisplay("MarkdownLine {Number}: {Text}")]
internal readonly record struct MarkdownLine(string Text, int Number);
