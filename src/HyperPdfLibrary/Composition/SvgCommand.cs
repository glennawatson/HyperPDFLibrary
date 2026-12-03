// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>Draws an SVG picture scaled to a box, through the form the document writes once for the picture.</summary>
/// <param name="Node">The structure node.</param>
/// <param name="Artifact">The kind of artifact when there is no node.</param>
/// <param name="Image">The picture.</param>
/// <param name="Box">The box.</param>
internal sealed record SvgCommand(StructNode? Node, PdfArtifactKind Artifact, PdfSvgImage Image, PdfCanvasBox Box) : DrawCommand(Node, Artifact)
{
    /// <inheritdoc/>
    internal override float Low => Box.Y;

    /// <inheritdoc/>
    internal override float High => Box.Y + Box.Height;

    /// <inheritdoc/>
    internal override void Write(ref PdfPageCanvas canvas, RenderState state)
    {
        // The parser gives every picture a size above zero, falling back to the default size.
        var scene = Image.Scene;
        var form = state.GetSvgForm(Image);
        canvas.DrawForm(form, Box.Width / scene.Width, 0F, 0F, Box.Height / scene.Height, Box.X, Box.Y);
    }

    /// <inheritdoc/>
    internal override DrawCommand Offset(float dx, float dy) => this with { Box = Box with { X = Box.X + dx, Y = Box.Y + dy } };
}
