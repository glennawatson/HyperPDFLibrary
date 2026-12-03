// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Composition;

/// <summary>Associates files with a block: with its structure element in a tagged document, otherwise with the page. It paints nothing.</summary>
/// <param name="Owner">The block's structure node, or <see langword="null"/> when the document is not tagged or the block has none.</param>
/// <param name="Files">The files.</param>
internal sealed record AssociatedFileCommand(StructNode? Owner, IReadOnlyList<PdfAttachmentSpec> Files) : DrawCommand(null, PdfArtifactKind.Layout)
{
    /// <inheritdoc/>
    internal override bool Paints => false;

    /// <inheritdoc/>
    internal override void Write(ref PdfPageCanvas canvas, RenderState state)
    {
        if (Owner is { } node && state.Creator.Tags is not null)
        {
            var element = state.GetElement(node);
            foreach (var file in Files)
            {
                _ = state.Creator.AddAssociatedFile(element, file);
            }

            return;
        }

        foreach (var file in Files)
        {
            _ = canvas.AddAssociatedFile(file);
        }
    }

    /// <inheritdoc/>
    internal override DrawCommand Offset(float dx, float dy) => this;
}
