// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>A piece of a formula: text, a row, a fraction, scripts, a root or brackets.</summary>
public abstract record PdfMathNode
{
    /// <summary>Gets the formula as plain linear text, such as <c>(a+b)/2</c>, for search and the default alternative text.</summary>
    /// <returns>The text.</returns>
    public abstract string ToLinearText();
}
