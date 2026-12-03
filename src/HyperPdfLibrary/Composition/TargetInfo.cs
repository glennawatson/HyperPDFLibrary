// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>A named place found in a layout pass, as a cross-reference shows it.</summary>
/// <param name="Name">The target's name, which is also its destination.</param>
/// <param name="PageNumber">The page it landed on, counted from 1.</param>
/// <param name="PageLabel">The page number as the page shows it.</param>
[DebuggerDisplay("TargetInfo: {Name} on {PageLabel}")]
internal sealed record TargetInfo(string Name, int PageNumber, string PageLabel)
{
    /// <summary>Gets the caption label and number, such as Figure 2, or <see langword="null"/> when the target is not a caption.</summary>
    internal string? Label { get; init; }

    /// <summary>Gets the caption number alone, such as 2, or <see langword="null"/> when the target is not a caption.</summary>
    internal string? Number { get; init; }

    /// <summary>Gets the text of the caption or heading, or <see langword="null"/> when the target has none.</summary>
    internal string? Text { get; init; }
}
