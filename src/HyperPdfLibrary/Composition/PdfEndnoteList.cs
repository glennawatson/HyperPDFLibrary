// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// The place the endnotes met so far are shown, in order, each with its number linked back to where it is used. Put one at the
/// end of a section for notes by section, or let the composer gather the rest at the end of the document.
/// </summary>
[DebuggerDisplay("PdfEndnoteList: {Title}")]
public sealed record PdfEndnoteList : PdfBlock
{
    /// <summary>Gets the heading shown above the notes, or <see langword="null"/> for none.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the style of the heading; the default is the first heading level.</summary>
    public string? TitleStyle { get; init; }
}
