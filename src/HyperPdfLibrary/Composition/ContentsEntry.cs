// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>A heading or caption found in a layout pass, which a table of contents or list of captions lists.</summary>
/// <param name="Kind">The caption kind, such as Figure, or <see langword="null"/> for a heading.</param>
/// <param name="Level">The heading's outline level, or zero for a caption.</param>
/// <param name="Text">The text the entry shows.</param>
/// <param name="Destination">The named destination of the heading or caption.</param>
/// <param name="PageNumber">The page it landed on, counted from 1.</param>
/// <param name="PageLabel">The page number as the page shows it.</param>
[DebuggerDisplay("ContentsEntry: {Level} {Text} {PageLabel}")]
internal sealed record ContentsEntry(string? Kind, int Level, string Text, string Destination, int PageNumber, string PageLabel);
