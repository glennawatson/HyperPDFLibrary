// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Editing;

namespace HyperPdfLibrary.Document;

/// <summary>What an edit that numbers direct pages works on.</summary>
/// <param name="Document">The document.</param>
/// <param name="Slots">The pages, in order.</param>
internal sealed record NumberingEdit(PdfDocument Document, List<PdfPageSlot> Slots);
