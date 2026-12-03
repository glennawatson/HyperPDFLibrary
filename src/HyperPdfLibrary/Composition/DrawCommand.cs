// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>One thing to draw on a page, laid out and waiting for the page to be written.</summary>
/// <param name="Node">The structure node the command belongs to, or <see langword="null"/> for an artifact.</param>
/// <param name="Artifact">The kind of artifact when <paramref name="Node"/> is <see langword="null"/>.</param>
[DebuggerDisplay("DrawCommand: {Node}")]
internal abstract record DrawCommand(StructNode? Node, PdfArtifactKind Artifact)
{
    /// <summary>Half, for the middle of a box.</summary>
    private const float Half = 0.5F;

    /// <summary>Gets a value indicating whether the command paints, so a tagged document must draw it inside marked content.</summary>
    internal virtual bool Paints => true;

    /// <summary>Gets the y the command belongs to when content is split between pages, such as a line's baseline or a box's middle; <see cref="float.NaN"/> for a command with no place.</summary>
    internal virtual float AnchorY => float.NaN;

    /// <summary>Gets the lowest y the command draws at; a command with no height gives its <see cref="AnchorY"/>.</summary>
    internal virtual float Low => AnchorY;

    /// <summary>Gets the highest y the command draws at; a command with no height gives its <see cref="AnchorY"/>.</summary>
    internal virtual float High => AnchorY;

    /// <summary>Gets the y of the middle of a box.</summary>
    /// <param name="box">The box.</param>
    /// <returns>The y.</returns>
    internal static float Middle(PdfCanvasBox box) => box.Y + (box.Height * Half);

    /// <summary>Gets the y halfway between two heights.</summary>
    /// <param name="low">One height.</param>
    /// <param name="high">The other height.</param>
    /// <returns>The y.</returns>
    internal static float Between(float low, float high) => (low + high) * Half;

    /// <summary>Writes the command to a page.</summary>
    /// <param name="canvas">The page.</param>
    /// <param name="state">The document being written.</param>
    internal abstract void Write(ref PdfPageCanvas canvas, RenderState state);

    /// <summary>Makes a copy that is moved.</summary>
    /// <param name="dx">How far to move right.</param>
    /// <param name="dy">How far to move up.</param>
    /// <returns>The moved command.</returns>
    internal abstract DrawCommand Offset(float dx, float dy);
}
