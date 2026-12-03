// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.PageObjects;

/// <summary>What a search edit does when the new text is wider than the old and text follows it on the line.</summary>
public enum PdfTextOverflow
{
    /// <summary>The match is refused, so nothing overlaps.</summary>
    Refuse = 0,

    /// <summary>The new text is made smaller to fit, down to half its size; past that the match is refused.</summary>
    Shrink = 1,

    /// <summary>The new text is written at its size and may overlap the text after it.</summary>
    Allow = 2,
}
