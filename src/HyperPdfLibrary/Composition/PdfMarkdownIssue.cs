// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>What a note from <see cref="PdfMarkdown.Convert(string, PdfMarkdownOptions?, CancellationToken)"/> is about.</summary>
public enum PdfMarkdownIssue
{
    /// <summary>Raw HTML, which is never interpreted, was shown as text or dropped.</summary>
    RawHtml = 0,

    /// <summary>An image the asset resolver did not supply, or that there was no resolver for; its alternative text was shown.</summary>
    MissingAsset = 1,

    /// <summary>An image at a remote address, which is refused unless the options allow it; its alternative text was shown.</summary>
    RemoteAsset = 2,

    /// <summary>A link with a scheme that could run code, such as <c>javascript:</c>; its text was shown without the link.</summary>
    UnsafeLink = 3,

    /// <summary>A footnote reference with no definition, or one inside its own note; it was shown as text.</summary>
    MissingFootnote = 4,

    /// <summary>Lists, quotes or chains of footnotes nested deeper than the options allow; the deeper content was shown as plain text.</summary>
    NestingTooDeep = 5,
}
