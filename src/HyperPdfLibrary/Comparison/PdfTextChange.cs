// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Comparison;

/// <summary>A run of words that differs between two pages, with where it is on each.</summary>
/// <param name="Kind">How it differs.</param>
/// <param name="BeforeText">The words on the first page, or empty.</param>
/// <param name="AfterText">The words on the second page, or empty.</param>
/// <param name="BeforeRects">Where the first page's words are, in user space.</param>
/// <param name="AfterRects">Where the second page's words are, in user space.</param>
[DebuggerDisplay("PdfTextChange: {Kind} '{BeforeText}' to '{AfterText}'")]
public sealed record PdfTextChange(PdfTextChangeKind Kind, string BeforeText, string AfterText, IReadOnlyList<PdfRectangle> BeforeRects, IReadOnlyList<PdfRectangle> AfterRects);
