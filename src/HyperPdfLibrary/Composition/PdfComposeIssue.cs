// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>What a <see cref="PdfComposeDiagnostic"/> is about. The values are stable, so a caller can match on them.</summary>
public enum PdfComposeIssue
{
    /// <summary>A note that fits no other kind.</summary>
    General = 0,

    /// <summary>A link, cross-reference or contents entry names a target that does not exist.</summary>
    MissingTarget = 1,

    /// <summary>Two blocks, captions or bookmarks have the same name.</summary>
    DuplicateTarget = 2,

    /// <summary>A block or inline cannot be used where it was used, and was dropped from the layout.</summary>
    UnsupportedContent = 3,

    /// <summary>Content is larger than any page and was shrunk, split or drawn past the edge of the text area.</summary>
    OversizedContent = 4,

    /// <summary>A size, margin, column or position cannot be used as given.</summary>
    InvalidGeometry = 5,

    /// <summary>Page numbers, contents or references still changed after the most layout passes allowed.</summary>
    LayoutNotSettled = 6,

    /// <summary>Cross-references show each other's text, so their text cannot be settled.</summary>
    ReferenceCycle = 7,

    /// <summary>A section break could not be made as asked and a new page was started.</summary>
    SectionBreakChanged = 8,

    /// <summary>A footnote was too long for its page and continues on the next one.</summary>
    NoteContinued = 9,

    /// <summary>A table of contents or list of captions has no entries.</summary>
    EmptyContents = 10,

    /// <summary>A custom component threw while it was measured or drawn.</summary>
    ComponentFailed = 11,

    /// <summary>The document's conformance profile does not allow a feature that was used.</summary>
    ProfileRestriction = 12,
}
