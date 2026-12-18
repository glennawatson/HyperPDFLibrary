// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Features;

/// <summary>The visual effect a page transition asks for when a page is shown in a presentation (ISO 32000-2 12.4.4.2).</summary>
public enum PdfTransitionStyle
{
    /// <summary>The new page replaces the old one at once.</summary>
    Replace = 0,

    /// <summary>Two lines sweep across the page, revealing the new one.</summary>
    Split = 1,

    /// <summary>Several lines sweep across the page, like blinds.</summary>
    Blinds = 2,

    /// <summary>A rectangle grows or shrinks to reveal the new page.</summary>
    Box = 3,

    /// <summary>A single line sweeps across the page.</summary>
    Wipe = 4,

    /// <summary>The old page dissolves into the new one.</summary>
    Dissolve = 5,

    /// <summary>The dissolve sweeps across the page as a glitter.</summary>
    Glitter = 6,

    /// <summary>The new page flies in or out, which a PDF 1.5 transition may scale.</summary>
    Fly = 7,

    /// <summary>The new page pushes the old one away.</summary>
    Push = 8,

    /// <summary>The new page covers the old one.</summary>
    Cover = 9,

    /// <summary>The old page uncovers the new one.</summary>
    Uncover = 10,

    /// <summary>The old page fades into the new one.</summary>
    Fade = 11,
}
