// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>A page as laid out: its size and every command to draw on it, waiting to be written.</summary>
[DebuggerDisplay("PagePlan: {Number}, {Commands.Count} commands")]
internal sealed class PagePlan
{
    /// <summary>Initializes a new instance of the <see cref="PagePlan"/> class.</summary>
    /// <param name="number">The page's place in the document, counted from 1.</param>
    /// <param name="section">The section the page belongs to.</param>
    /// <param name="sectionPage">The page's place in its section, counted from 1.</param>
    /// <param name="displayNumber">The number the page shows, which a section can restart.</param>
    internal PagePlan(int number, SectionInfo section, int sectionPage, int displayNumber)
    {
        Number = number;
        Section = section;
        SectionPage = sectionPage;
        DisplayNumber = displayNumber;
    }

    /// <summary>Gets the page's place in the document, counted from 1.</summary>
    internal int Number { get; }

    /// <summary>Gets the section the page belongs to, whose setup, header and footer the page has.</summary>
    internal SectionInfo Section { get; }

    /// <summary>Gets the page's place in its section, counted from 1.</summary>
    internal int SectionPage { get; }

    /// <summary>Gets the number the page shows.</summary>
    internal int DisplayNumber { get; }

    /// <summary>Gets the number the page shows as written, its page label.</summary>
    internal string Label => NumberText.Format(DisplayNumber, Section.Setup.PageNumberFormat);

    /// <summary>Gets or sets a value indicating whether the page was added blank so the next section starts on an odd or even page.</summary>
    internal bool IsBlank { get; set; }

    /// <summary>Gets or sets a value indicating whether the page shows its header and footer; only an added blank page can hide them.</summary>
    internal bool ShowsRunningContent { get; set; } = true;

    /// <summary>Gets the commands to draw, in order.</summary>
    internal List<DrawCommand> Commands { get; } = [];

    /// <summary>Gets the room floating frames take from the text beside them on the page.</summary>
    internal List<Exclusion> Exclusions { get; } = [];
}
