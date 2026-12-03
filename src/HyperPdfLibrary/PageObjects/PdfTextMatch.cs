// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.PageObjects;

/// <summary>A match of a search edit: the text found, the glyphs it covers, and whether and how it would be replaced.</summary>
/// <param name="Text">The text found, as the page shows it.</param>
/// <param name="Bounds">The glyphs' boxes together, in user space.</param>
/// <param name="Parts">The glyphs covered, one part per text object, in reading order.</param>
/// <param name="Size">The size the new text would be written at, in user space units.</param>
/// <param name="Issue">Why the match is refused, or <see cref="PdfTextEditIssue.None"/>.</param>
/// <param name="Reason">The refusal in words, or <see langword="null"/>.</param>
[DebuggerDisplay("PdfTextMatch: {Text} {Issue}")]
public sealed record PdfTextMatch(string Text, PdfRectangle Bounds, IReadOnlyList<PdfTextMatchPart> Parts, float Size, PdfTextEditIssue Issue, string? Reason)
{
    /// <summary>Gets a value indicating whether the match would be replaced.</summary>
    public bool CanApply => Issue == PdfTextEditIssue.None;

    /// <summary>
    /// Gets the drawing of a form the match is inside, or <see langword="null"/> for text drawn by the page itself. Each drawing
    /// of a form is its own object, so matches in two drawings of one form name different objects.
    /// </summary>
    public PdfFormObject? Form { get; init; }
}
