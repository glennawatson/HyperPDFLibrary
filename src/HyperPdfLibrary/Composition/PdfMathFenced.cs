// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>Content between brackets that grow to its height.</summary>
/// <param name="Content">The content.</param>
[DebuggerDisplay("PdfMathFenced: {Open}{Close}")]
public sealed record PdfMathFenced(PdfMathNode Content) : PdfMathNode
{
    /// <summary>Gets the opening bracket; empty for none.</summary>
    public string Open { get; init; } = "(";

    /// <summary>Gets the closing bracket; empty for none.</summary>
    public string Close { get; init; } = ")";

    /// <inheritdoc/>
    public override string ToLinearText() => $"{Open}{Content.ToLinearText()}{Close}";
}
