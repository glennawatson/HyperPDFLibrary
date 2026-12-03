// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>A column break: the next block starts at the top of the next column, or of the next page after the last column. Outside columns it starts a new page.</summary>
[DebuggerDisplay("PdfColumnBreak")]
public sealed record PdfColumnBreak : PdfBlock
{
    /// <summary>Gets a column break.</summary>
    public static PdfColumnBreak Instance { get; } = new();
}
