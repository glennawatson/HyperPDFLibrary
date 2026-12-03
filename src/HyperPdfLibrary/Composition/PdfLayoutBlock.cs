// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>Where a block with an <see cref="PdfBlock.Id"/> landed: one fragment for each page it is on, in order.</summary>
/// <param name="Id">The block's id.</param>
/// <param name="Fragments">The parts of the block, one for each page or column it is on.</param>
[DebuggerDisplay("PdfLayoutBlock: {Id}, {Fragments.Count} fragments")]
public sealed record PdfLayoutBlock(string Id, IReadOnlyList<PdfLayoutFragment> Fragments)
{
    /// <summary>Gets the page the block starts on, or zero when nothing of it was placed.</summary>
    public int FirstPage => Fragments.Count > 0 ? Fragments[0].PageNumber : 0;

    /// <summary>Gets the page the block ends on, or zero when nothing of it was placed.</summary>
    public int LastPage => Fragments.Count > 0 ? Fragments[^1].PageNumber : 0;
}
