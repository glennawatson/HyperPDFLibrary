// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>The part of a block that landed on one page.</summary>
/// <param name="PageNumber">The page, counted from 1 among the composed pages.</param>
/// <param name="Bounds">The area the part takes, in points from the bottom left corner of the page.</param>
[DebuggerDisplay("PdfLayoutFragment: page {PageNumber}, {Bounds}")]
public readonly record struct PdfLayoutFragment(int PageNumber, PdfCanvasBox Bounds);
