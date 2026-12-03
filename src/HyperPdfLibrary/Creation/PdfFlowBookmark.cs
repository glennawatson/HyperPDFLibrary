// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>
/// An outline entry (bookmark) for the block after it, such as a table styled as a section header. It takes no space and
/// draws nothing. The entry points at where the next block starts, and it is added whether or not
/// <see cref="PdfFlowOptions.Outline"/> is set. Its level follows the same order as headings: at most one level below the
/// heading or bookmark before it, and headings after it nest under it. By default
/// <see cref="PdfFlowBlock.KeepWithNext"/> is <see langword="true"/>, so the entry lands on the page of the block it names.
/// </summary>
[DebuggerDisplay("PdfFlowBookmark: {Level} {Title}")]
public sealed record PdfFlowBookmark : PdfFlowBlock
{
    /// <summary>Initializes a new instance of the <see cref="PdfFlowBookmark"/> class.</summary>
    /// <param name="level">The outline level, 1 to 6.</param>
    /// <param name="title">The title shown in the outline.</param>
    public PdfFlowBookmark(int level, string title)
    {
        Level = level;
        Title = title;
        KeepWithNext = true;
    }

    /// <summary>Gets the outline level, 1 to 6.</summary>
    public int Level { get; init; }

    /// <summary>Gets the title shown in the outline.</summary>
    public string Title { get; init; }
}
