// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>Names a place on the page that links and outline entries can jump to. It paints nothing.</summary>
/// <param name="Name">The bookmark's name.</param>
/// <param name="X">The x of the place.</param>
/// <param name="Y">The y of the place.</param>
internal sealed record DestinationCommand(string Name, float X, float Y) : DrawCommand(null, PdfArtifactKind.Layout)
{
    /// <summary>How far below its y a place counts as being when content is split, so it goes with the content below it.</summary>
    private const float PlaceDrop = 0.01F;

    /// <inheritdoc/>
    internal override bool Paints => false;

    /// <summary>Gets the label cross-references show for the place, such as Figure 2, or <see langword="null"/>.</summary>
    internal string? Label { get; init; }

    /// <summary>Gets the number cross-references show for the place, or <see langword="null"/>.</summary>
    internal string? Number { get; init; }

    /// <summary>Gets the text cross-references show for the place, such as a heading's words, or <see langword="null"/>.</summary>
    internal string? Text { get; init; }

    /// <summary>Gets the level of the table of contents entry the place makes, or zero for none.</summary>
    internal int EntryLevel { get; init; }

    /// <summary>Gets the kind of caption the entry is for, or <see langword="null"/> for a heading.</summary>
    internal string? EntryKind { get; init; }

    /// <summary>Gets the text of the entry, or <see langword="null"/> for <see cref="Text"/>.</summary>
    internal string? EntryText { get; init; }

    /// <inheritdoc/>
    internal override float Low => Y - PlaceDrop;

    /// <inheritdoc/>
    internal override float High => Low;

    /// <inheritdoc/>
    internal override void Write(ref PdfPageCanvas canvas, RenderState state) => state.AddDestination(Name, X, Y);

    /// <inheritdoc/>
    internal override DrawCommand Offset(float dx, float dy) => this with { X = X + dx, Y = Y + dy };
}
