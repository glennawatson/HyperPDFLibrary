// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>A square root, or a root of another degree when it has an index.</summary>
/// <param name="Radicand">The part under the root sign.</param>
[DebuggerDisplay("PdfMathRoot")]
public sealed record PdfMathRoot(PdfMathNode Radicand) : PdfMathNode
{
    /// <summary>Gets the degree written in the crook of the sign, such as 3 for a cube root, or <see langword="null"/> for a square root.</summary>
    public PdfMathNode? Index { get; init; }

    /// <inheritdoc/>
    public override string ToLinearText() => Index is { } index ? $"root({index.ToLinearText()}, {Radicand.ToLinearText()})" : $"sqrt({Radicand.ToLinearText()})";
}
