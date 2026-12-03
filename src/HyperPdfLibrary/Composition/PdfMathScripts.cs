// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text;

namespace HyperPdfLibrary.Composition;

/// <summary>A base with a superscript, a subscript or both, such as x² or a₁.</summary>
/// <param name="Base">The base.</param>
[DebuggerDisplay("PdfMathScripts")]
public sealed record PdfMathScripts(PdfMathNode Base) : PdfMathNode
{
    /// <summary>Gets the raised script, or <see langword="null"/> for none.</summary>
    public PdfMathNode? Superscript { get; init; }

    /// <summary>Gets the lowered script, or <see langword="null"/> for none.</summary>
    public PdfMathNode? Subscript { get; init; }

    /// <inheritdoc/>
    public override string ToLinearText()
    {
        var text = new StringBuilder(Base.ToLinearText());
        if (Subscript is { } subscript)
        {
            _ = text.Append('_').Append(Group(subscript));
        }

        if (Superscript is { } superscript)
        {
            _ = text.Append('^').Append(Group(superscript));
        }

        return text.ToString();
    }

    /// <summary>Writes a script, in brackets when it is longer than one character.</summary>
    /// <param name="node">The script.</param>
    /// <returns>The text.</returns>
    private static string Group(PdfMathNode node)
    {
        var text = node.ToLinearText();
        return text.Length == 1 ? text : $"({text})";
    }
}
