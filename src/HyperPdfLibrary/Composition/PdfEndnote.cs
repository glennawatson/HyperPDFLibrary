// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// An endnote: a number in the text that links to the note, and the note itself in the next <see cref="PdfEndnoteList"/>, or at
/// the end of the document when no list follows. The note's number links back to where it is used. A note may hold any blocks.
/// </summary>
/// <param name="Content">The note's blocks.</param>
[DebuggerDisplay("PdfEndnote")]
public sealed record PdfEndnote(IReadOnlyList<PdfBlock> Content) : PdfInline
{
    /// <summary>Gets the number format of the note's number; the default is decimal digits.</summary>
    public PdfNumberFormat NumberFormat { get; init; }

    /// <summary>Makes an endnote from one paragraph of text.</summary>
    /// <param name="text">The note's text.</param>
    /// <returns>The endnote.</returns>
    public static PdfEndnote Of(string text) => new([PdfParagraph.Of(text)]);
}
