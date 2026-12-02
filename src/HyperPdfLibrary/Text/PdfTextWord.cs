// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Text;

/// <summary>A word on a text page: a run of shown characters between whitespace, generated spaces and line breaks.</summary>
/// <param name="Text">The word's text, as <see cref="PdfTextPage.Text"/> reads it.</param>
/// <param name="Box">The box joining the glyph boxes of the word's shown characters, in user space; empty when the word has none.</param>
/// <param name="Start">The index of the word's first character.</param>
/// <param name="Count">The number of characters in the word.</param>
[DebuggerDisplay("PdfTextWord: {Text} [{Start}+{Count}]")]
public readonly record struct PdfTextWord(string Text, PdfRectangle Box, int Start, int Count);
