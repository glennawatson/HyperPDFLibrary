// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>
/// A reusable piece of a report that measures and draws itself, such as a KPI card, a timeline or a diagram, placed with a
/// <see cref="PdfCustomBlock"/> or drawn inline with a <see cref="PdfInlineGraphic"/>. The composer calls <see cref="Measure"/>
/// once and then <see cref="Draw"/> once each time the document is laid out; neither may change anything outside the component,
/// and both must give the same result for the same input so every layout pass agrees. The drawing is recorded and placed by the
/// composer, so a component never sees page coordinates.
/// </summary>
public interface IPdfComponent
{
    /// <summary>Works out the component's size for the room it is given.</summary>
    /// <param name="context">The room available and the document's styles.</param>
    /// <returns>The size, and where the component may be split across pages.</returns>
    PdfComponentSize Measure(PdfComponentMeasureContext context);

    /// <summary>Draws the component at the size <see cref="Measure"/> gave.</summary>
    /// <param name="canvas">Where to draw, in points from the component's bottom left corner.</param>
    void Draw(PdfComponentCanvas canvas);
}
