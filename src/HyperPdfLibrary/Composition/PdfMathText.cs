// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>Text in a formula: an identifier, number, operator or words.</summary>
/// <param name="Text">The text.</param>
/// <param name="Kind">What the text is.</param>
[DebuggerDisplay("PdfMathText: {Kind} {Text}")]
public sealed record PdfMathText(string Text, PdfMathTextKind Kind) : PdfMathNode
{
    /// <summary>Makes an identifier.</summary>
    /// <param name="text">The name.</param>
    /// <returns>The node.</returns>
    public static PdfMathText Identifier(string text) => new(text, PdfMathTextKind.Identifier);

    /// <summary>Makes a number.</summary>
    /// <param name="text">The number as written.</param>
    /// <returns>The node.</returns>
    public static PdfMathText Number(string text) => new(text, PdfMathTextKind.Number);

    /// <summary>Makes an operator.</summary>
    /// <param name="text">The operator.</param>
    /// <returns>The node.</returns>
    public static PdfMathText Operator(string text) => new(text, PdfMathTextKind.Operator);

    /// <inheritdoc/>
    public override string ToLinearText() => Text;
}
