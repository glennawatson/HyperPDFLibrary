// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>A fraction: a numerator over a denominator with a bar between them.</summary>
/// <param name="Numerator">The part above the bar.</param>
/// <param name="Denominator">The part below the bar.</param>
[DebuggerDisplay("PdfMathFraction")]
public sealed record PdfMathFraction(PdfMathNode Numerator, PdfMathNode Denominator) : PdfMathNode
{
    /// <inheritdoc/>
    public override string ToLinearText() => $"({Numerator.ToLinearText()})/({Denominator.ToLinearText()})";
}
