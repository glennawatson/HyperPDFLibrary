// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>How a composition is laid out.</summary>
[DebuggerDisplay("PdfComposeOptions")]
public sealed record PdfComposeOptions
{
    /// <summary>The number of layout passes allowed when nothing else is asked for.</summary>
    private const int DefaultPasses = 6;

    /// <summary>Gets the options that change nothing.</summary>
    public static PdfComposeOptions Default { get; } = new();

    /// <summary>Gets the number of layout passes allowed when nothing else is asked for.</summary>
    public static int DefaultMaximumPasses => DefaultPasses;

    /// <summary>Gets the clock that dates <see cref="PdfFieldKind.Date"/> fields, or <see langword="null"/> for the system clock. Give a fixed clock to get the same file every time.</summary>
    public TimeProvider? Clock { get; init; }

    /// <summary>
    /// Gets a value indicating whether the report says where every block with an <see cref="PdfBlock.Id"/> landed. It is off by
    /// default so ordinary documents keep no extra records.
    /// </summary>
    public bool CaptureLayout { get; init; }

    /// <summary>
    /// Gets a value indicating whether composing fails with a <see cref="PdfCompositionException"/> when any note is at least
    /// <see cref="StrictSeverity"/>. The whole document is laid out before any page is added, so a strict failure adds nothing to
    /// the document.
    /// </summary>
    public bool Strict { get; init; }

    /// <summary>Gets the least severity that makes a strict composition fail; the default fails on errors only.</summary>
    public PdfComposeSeverity StrictSeverity { get; init; } = PdfComposeSeverity.Error;

    /// <summary>
    /// Gets the most times the document is laid out to settle page counts, contents, cross-references and balanced columns. A
    /// document that uses none of them is laid out once. When the values still change after the last pass, the last pass is
    /// kept and a <see cref="PdfComposeIssue.LayoutNotSettled"/> note says so.
    /// </summary>
    public int MaximumPasses { get; init; } = DefaultMaximumPasses;

    /// <summary>Gets what finds the places a word may be hyphenated, or <see langword="null"/> to hyphenate only at soft hyphens.</summary>
    public IPdfHyphenator? Hyphenator { get; init; }

    /// <summary>Gets how form controls in the composition are written.</summary>
    public PdfFormControlMode FormControls { get; init; }
}
