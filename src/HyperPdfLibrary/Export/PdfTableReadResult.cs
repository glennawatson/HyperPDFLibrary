// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Export;

/// <summary>The logical tables of a document, and notes on tables that looked related but were not joined.</summary>
/// <param name="Tables">The tables, in reading order.</param>
/// <param name="Notes">A note for each uncertain join that was not made, naming the page the second table starts on.</param>
[DebuggerDisplay("PdfTableReadResult: {Tables.Count} tables, {Notes.Count} notes")]
public sealed record PdfTableReadResult(IReadOnlyList<PdfLogicalTable> Tables, IReadOnlyList<PdfTableJoinNote> Notes);
