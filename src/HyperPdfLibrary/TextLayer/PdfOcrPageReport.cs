// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.TextLayer;

/// <summary>What text recognition did on one page. Word bounds are on the page as shown, in points from the top left.</summary>
/// <param name="PageIndex">The zero based page.</param>
/// <param name="Regions">The regions recognised.</param>
/// <param name="RegionsWithText">The image regions skipped because they already hold text.</param>
/// <param name="Words">The words kept.</param>
/// <param name="LowConfidenceWords">The words dropped for low confidence.</param>
/// <param name="DuplicateWords">The words dropped because the page already has text there.</param>
/// <param name="WordsWritten">The words written to the invisible text layer.</param>
[DebuggerDisplay("PdfOcrPageReport: page {PageIndex}, {Words.Count} words")]
public sealed record PdfOcrPageReport(
    int PageIndex,
    IReadOnlyList<PdfViewerRect> Regions,
    IReadOnlyList<PdfViewerRect> RegionsWithText,
    IReadOnlyList<PdfOcrWord> Words,
    IReadOnlyList<PdfOcrWord> LowConfidenceWords,
    IReadOnlyList<PdfOcrWord> DuplicateWords,
    int WordsWritten);
