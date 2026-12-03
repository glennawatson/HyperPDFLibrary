// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>What a piece of text in a formula is, which sets how it is drawn.</summary>
public enum PdfMathTextKind
{
    /// <summary>A variable or function name; a single letter is drawn in italic.</summary>
    Identifier = 0,

    /// <summary>A number, drawn upright.</summary>
    Number = 1,

    /// <summary>An operator such as + or =, drawn upright with space either side.</summary>
    Operator = 2,

    /// <summary>Plain words, drawn upright.</summary>
    Text = 3,
}
