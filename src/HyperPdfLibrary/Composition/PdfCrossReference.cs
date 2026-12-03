// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// A reference to a named target that shows its caption label, number, text or page, such as "see Figure 2 on page 7". The
/// target is a block with an <see cref="PdfBlock.Id"/>, a caption, a heading with an id or a <see cref="PdfBookmark"/>, before or
/// after the reference. The text comes from the finished layout, so it follows renumbering. A target that does not exist shows
/// <c>??</c> and is reported as a <see cref="PdfComposeIssue.MissingTarget"/>.
/// </summary>
/// <param name="Target">The name of the target.</param>
[DebuggerDisplay("PdfCrossReference: {Target} {Display}")]
public sealed record PdfCrossReference(string Target) : PdfInline
{
    /// <summary>Gets what the reference shows.</summary>
    public PdfReferenceDisplay Display { get; init; }

    /// <summary>Gets a value indicating whether the reference links to its target.</summary>
    public bool IsLink { get; init; } = true;

    /// <summary>Gets the name of a character style to lay over the paragraph's formatting, or <see langword="null"/> for none.</summary>
    public string? Style { get; init; }

    /// <summary>Gets formatting laid over the style, or <see langword="null"/> for none.</summary>
    public PdfCharacterFormat? Format { get; init; }

    /// <summary>Makes a reference that shows a target's caption label, such as Figure 2.</summary>
    /// <param name="target">The target's name.</param>
    /// <returns>The reference.</returns>
    public static PdfCrossReference ToLabel(string target) => new(target);

    /// <summary>Makes a reference that shows the number of the page a target is on.</summary>
    /// <param name="target">The target's name.</param>
    /// <returns>The reference.</returns>
    public static PdfCrossReference ToPage(string target) => new(target) { Display = PdfReferenceDisplay.Page };
}
