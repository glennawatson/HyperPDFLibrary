// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// A formula in the text of a paragraph, laid out from a tree of math nodes in the paragraph's typeface and wrapped as one unit.
/// In a tagged document it is a <c>Formula</c> element whose alternative text is <see cref="AlternativeText"/> or, when that is
/// not set, the formula's linear text. <see cref="FromMathML"/> reads the presentation MathML elements most formulas use.
/// </summary>
/// <param name="Content">The formula.</param>
[DebuggerDisplay("PdfMath: {Content}")]
public sealed record PdfMath(PdfMathNode Content) : PdfInline
{
    /// <summary>Gets what the formula says, for people who cannot see it, such as "x squared plus one"; <see langword="null"/> uses its linear text.</summary>
    public string? AlternativeText { get; init; }

    /// <summary>
    /// Reads a formula from presentation MathML: <c>math</c>, <c>mrow</c>, <c>mi</c>, <c>mn</c>, <c>mo</c>, <c>mtext</c>,
    /// <c>mspace</c>, <c>mfrac</c>, <c>msup</c>, <c>msub</c>, <c>msubsup</c>, <c>msqrt</c>, <c>mroot</c>, <c>mfenced</c>, and the
    /// first child of <c>semantics</c>. Other elements are read as rows of their children. Document type declarations and
    /// external entities are refused.
    /// </summary>
    /// <param name="mathML">The MathML.</param>
    /// <returns>The formula, with the MathML's <c>alttext</c> as its alternative text when it has one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mathML"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">The text is not well formed MathML.</exception>
    public static PdfMath FromMathML(string mathML)
    {
        ArgumentNullException.ThrowIfNull(mathML);
        var content = MathMLReader.Read(mathML, out var alternative);
        return new(content) { AlternativeText = alternative };
    }

    /// <summary>Gets the formula's linear text.</summary>
    /// <returns>The text.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal string GetText() => Content.ToLinearText();
}
