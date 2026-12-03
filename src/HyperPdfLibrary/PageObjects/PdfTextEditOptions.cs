// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.PageObjects;

/// <summary>How <see cref="PdfTextSearchEditing"/> finds matches and writes the new text.</summary>
[DebuggerDisplay("PdfTextEditOptions: {Font}, overflow {Overflow}")]
public sealed record PdfTextEditOptions
{
    /// <summary>Gets the options with the defaults.</summary>
    public static PdfTextEditOptions Default { get; } = new();

    /// <summary>Gets a value indicating whether letter case is ignored when searching.</summary>
    public bool IgnoreCase { get; init; }

    /// <summary>
    /// Gets the look the new text is written in. The old font may be a subset without the new letters, so the new text is
    /// written in a standard font; its size and colour are the first matched glyph's.
    /// </summary>
    public AppearanceFont Font { get; init; } = AppearanceFont.Helvetica;

    /// <summary>Gets a font that has the letters the bundled font of that look lacks, or <see langword="null"/>.</summary>
    public PdfFontSource? Fallback { get; init; }

    /// <summary>Gets what happens when the new text is wider than the old and text follows it on the line.</summary>
    public PdfTextOverflow Overflow { get; init; }

    /// <summary>
    /// Gets a value indicating whether matches in tagged content may be replaced. The new text is written outside the marked
    /// content, so the structure tree no longer holds it; matches there are refused by default.
    /// </summary>
    public bool AllowTaggedContent { get; init; }

    /// <summary>
    /// Gets a value indicating whether text inside the form objects drawn on the page is searched. Each drawing of a form is
    /// searched on its own and its matches name it in <see cref="PdfTextMatch.Form"/>. Replacing a match inside a form writes
    /// that drawing as a new form, so the form's other drawings, on this page or others, keep the old text; pass the matches to
    /// replace to <see cref="PdfTextSearchEditing.Apply(PdfPageContent, PdfTextEditPlan, IReadOnlyCollection{PdfTextMatch})"/>
    /// to choose which drawings change. Forms are not searched by default.
    /// </summary>
    public bool SearchForms { get; init; }
}
