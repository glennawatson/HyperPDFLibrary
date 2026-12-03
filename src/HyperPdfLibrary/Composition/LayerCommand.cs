// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>Starts or ends the content of a layer: an optional content marked content sequence (<c>/OC /name BDC</c> ... <c>EMC</c>).</summary>
/// <param name="Layer">The name of the layer.</param>
/// <param name="Begin">Whether the command starts the layer's content; otherwise it ends it.</param>
internal sealed record LayerCommand(string Layer, bool Begin) : DrawCommand(null, PdfArtifactKind.Layout)
{
    /// <inheritdoc/>
    internal override bool Paints => false;

    /// <inheritdoc/>
    internal override void Write(ref PdfPageCanvas canvas, RenderState state)
    {
        if (!state.Layers.TryGetValue(Layer, out var group))
        {
            return;
        }

        if (Begin)
        {
            var name = canvas.Resources.AddProperties(group);
            canvas.Content.BeginMarkedContent("OC"u8, name.Utf8);
            return;
        }

        canvas.Content.EndMarkedContent();
    }

    /// <inheritdoc/>
    internal override DrawCommand Offset(float dx, float dy) => this;
}
