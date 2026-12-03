// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Composition;

/// <summary>A block of a section's content that is laid out from top to bottom: a paragraph, list, table, frame, image, chart, barcode, rule or page break.</summary>
[DebuggerDisplay("PdfBlock")]
public abstract record PdfBlock
{
    /// <summary>Initializes a new instance of the <see cref="PdfBlock"/> class; only the blocks in this library derive from it.</summary>
    private protected PdfBlock()
    {
    }

    /// <summary>
    /// Gets a name for the block that stays the same between runs, or <see langword="null"/> for none. A named block is a link
    /// and cross-reference target, and when <see cref="PdfComposeOptions.CaptureLayout"/> is set the report says where it landed.
    /// </summary>
    public string? Id { get; init; }

    /// <summary>Gets the name of the <see cref="PdfLayerDefinition"/> the block is drawn in, or <see langword="null"/> to draw it on every view and print.</summary>
    public string? Layer { get; init; }

    /// <summary>Gets a value indicating whether the block crosses every column of a section laid out in columns, rather than sitting in one column.</summary>
    public bool SpanColumns { get; init; }

    /// <summary>
    /// Gets the files associated with the block, such as the data behind a table or chart. In a tagged document they belong to
    /// the block's structure element; otherwise to the page the block starts on.
    /// </summary>
    public IReadOnlyList<PdfAttachmentSpec> AssociatedFiles { get; init; } = [];
}
