// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>Where a section starts.</summary>
public enum PdfSectionBreak
{
    /// <summary>On a new page.</summary>
    NextPage = 0,

    /// <summary>
    /// On the same page, below the section before, when the paper size, orientation and side margins are the same; a section
    /// that changes them starts a new page and a <see cref="PdfComposeIssue.SectionBreakChanged"/> note says so. The shared page
    /// keeps the header, footer and page setup of the section that started it.
    /// </summary>
    Continuous = 1,

    /// <summary>On the next odd page (a right hand page in a bound book), adding a blank page when the section before ends on an odd page.</summary>
    OddPage = 2,

    /// <summary>On the next even page (a left hand page in a bound book), adding a blank page when the section before ends on an even page.</summary>
    EvenPage = 3,
}
