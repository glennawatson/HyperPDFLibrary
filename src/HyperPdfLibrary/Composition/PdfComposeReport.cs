// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>What composing a document did.</summary>
/// <param name="PageCount">The number of pages added to the document.</param>
/// <param name="Notes">Things that could not be done as asked, in plain words; empty when everything was.</param>
[DebuggerDisplay("PdfComposeReport: {PageCount} pages, {Notes.Count} notes")]
public sealed record PdfComposeReport(int PageCount, IReadOnlyList<string> Notes)
{
    /// <summary>Gets the same notes as <see cref="Notes"/>, each with its kind, severity, block and page.</summary>
    public IReadOnlyList<PdfComposeDiagnostic> Diagnostics { get; init; } = [];

    /// <summary>Gets where each block with an <see cref="PdfBlock.Id"/> landed, in document order; empty unless <see cref="PdfComposeOptions.CaptureLayout"/> is set.</summary>
    public IReadOnlyList<PdfLayoutBlock> Blocks { get; init; } = [];

    /// <summary>Gets the number of times the document was laid out before its page numbers, contents and references settled.</summary>
    public int Passes { get; init; } = 1;

    /// <summary>Gets the index, counted from 0, that the first page of the composition has in the document.</summary>
    public int FirstPageIndex { get; init; }

    /// <summary>
    /// Gets the interactive form controls the composition placed, with their pages and rectangles, in reading order; pass the
    /// report to <see cref="PdfComposer.AddFormFields(HyperPdfLibrary.Document.PdfDocument, PdfComposeReport, CancellationToken)"/>
    /// to make the fields. Empty when <see cref="PdfComposeOptions.FormControls"/> is <see cref="PdfFormControlMode.PrintOnly"/>.
    /// </summary>
    public IReadOnlyList<PdfComposedWidget> FormWidgets { get; init; } = [];

    /// <summary>Gets a value indicating whether any note is an <see cref="PdfComposeSeverity.Error"/>.</summary>
    public bool HasErrors
    {
        get
        {
            foreach (var diagnostic in Diagnostics)
            {
                if (diagnostic.Severity == PdfComposeSeverity.Error)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Finds where a block landed.</summary>
    /// <param name="id">The block's <see cref="PdfBlock.Id"/>.</param>
    /// <returns>The block's place, or <see langword="null"/> when no block with that id was captured.</returns>
    public PdfLayoutBlock? FindBlock(string id)
    {
        foreach (var block in Blocks)
        {
            if (string.Equals(block.Id, id, StringComparison.Ordinal))
            {
                return block;
            }
        }

        return null;
    }
}
