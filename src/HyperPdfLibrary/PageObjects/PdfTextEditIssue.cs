// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.PageObjects;

/// <summary>Why a match of a search edit is refused.</summary>
public enum PdfTextEditIssue
{
    /// <summary>The match is not refused.</summary>
    None = 0,

    /// <summary>The match starts or ends inside a glyph that shows several letters, such as an <c>fi</c> ligature.</summary>
    Ligature = 1,

    /// <summary>The match runs over more than one line.</summary>
    MultipleLines = 2,

    /// <summary>The match is right-to-left text, whose glyph order cannot be edited safely.</summary>
    RightToLeft = 3,

    /// <summary>The match is in tagged content; the new text would fall outside the structure tree.</summary>
    TaggedContent = 4,

    /// <summary>The new text is wider than the old and would overlap the text after it.</summary>
    Overflow = 5,
}
