// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Composition;

/// <summary>Records where an interactive form control was placed, so the field and its widget can be made once the document is written.</summary>
/// <param name="Field">The control.</param>
/// <param name="Box">Where the widget goes.</param>
internal sealed record FormWidgetCommand(PdfFormField Field, PdfCanvasBox Box) : DrawCommand(null, PdfArtifactKind.Layout)
{
    /// <inheritdoc/>
    internal override bool Paints => false;

    /// <inheritdoc/>
    internal override float Low => Box.Y;

    /// <inheritdoc/>
    internal override float High => Box.Y + Box.Height;

    /// <inheritdoc/>
    internal override void Write(ref PdfPageCanvas canvas, RenderState state)
    {
        var bounds = new PdfRectangle(Box.X, Box.Y, Box.X + Box.Width, Box.Y + Box.Height);

        // Content pushed millions of points off the page has too few bits left to keep a field's size, so it gets no widget.
        // A field given no size is still recorded, so that making the form refuses it.
        if (Box is { Width: > 0, Height: > 0 } && !FormFieldArguments.CanPlace(bounds))
        {
            return;
        }

        state.FormWidgets.Add(new(Field, state.PageNumber, bounds));
    }

    /// <inheritdoc/>
    internal override DrawCommand Offset(float dx, float dy) => this with { Box = Box with { X = Box.X + dx, Y = Box.Y + dy } };
}
