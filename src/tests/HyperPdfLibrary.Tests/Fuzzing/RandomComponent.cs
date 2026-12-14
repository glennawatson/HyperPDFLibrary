// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>A component that measures itself in good and bad ways, offers break points and draws every kind of shape, or throws.</summary>
/// <param name="size">How it measures itself, below <see cref="Sizes"/>.</param>
/// <param name="shape">How it draws, below <see cref="Shapes"/>.</param>
/// <param name="font">The typeface of its text.</param>
/// <param name="image">A picture it draws.</param>
/// <param name="svg">A vector picture it draws.</param>
internal sealed class RandomComponent(int size, int shape, PdfCanvasFont font, PdfCreatedImage image, PdfSvgImage svg) : IPdfComponent
{
    /// <summary>The number of ways of drawing.</summary>
    internal const int Shapes = 8;

    /// <summary>The size a simple component takes.</summary>
    private const float Side = 30F;

    /// <summary>Half that size.</summary>
    private const float Half = 15F;

    /// <summary>The break points of a tall component, out of order, repeated and out of range.</summary>
    private static readonly float[] MessyBreaks = [40F, 80F, 120F, 120F, -1F, float.NaN, 100_000F, 200F];

    /// <summary>Break points that split a component in three.</summary>
    private static readonly float[] EvenBreaks = [Side, Side + Side];

    /// <summary>The ways of measuring.</summary>
    private static readonly Func<PdfComponentMeasureContext, PdfComponentSize>[] Measures =
    [
        static _ => new(Side + Side, Side),
        static c => new(c.AvailableWidth, c.AvailableHeight * MessyBreaks[0]) { BreakPoints = MessyBreaks },
        static c => new(c.AvailableWidth + c.AvailableWidth, Side),
        static _ => new(float.NaN, Side),
        static _ => new(Side, -1F),
        static c => new(Side, c.AvailableHeight + Side),
        static _ => new(Side, Side + Side + Side) { BreakPoints = EvenBreaks },
        static _ => throw new InvalidOperationException("Cannot measure."),
    ];

    /// <summary>Gets the number of ways of measuring.</summary>
    internal static int Sizes => Measures.Length;

    /// <inheritdoc/>
    public PdfComponentSize Measure(PdfComponentMeasureContext context) => Measures[size](context);

    /// <inheritdoc/>
    public void Draw(PdfComponentCanvas canvas)
    {
        var pen = new PdfPen(PdfCanvasColor.Black, 1F);
        canvas.FillRectangle(new(0F, 0F, canvas.Width, Half), PdfCanvasColor.Gray(1F));
        canvas.StrokeLine(pen, 0F, 0F, canvas.Width, canvas.Height);
        var path = new PdfComponentPath().MoveTo(1F, 1F).LineTo(Half, 1F).CurveTo(Half, Half, Half, Side, 1F, Side).Close()
            .Rectangle(1F, Side, Half, Half).Ellipse(Half, Side, Half, Half);
        canvas.DrawPath(path, int.IsEvenInteger(shape) ? PdfCanvasColor.Rgb(1F, 0F, 0F) : null, shape > 1 ? pen : null);
        canvas.DrawText(font, Half, PdfCanvasColor.Black, 1F, Side, "Drawn");
        canvas.DrawImage(image, new(0F, canvas.Height - Half, Half, Half));
        canvas.DrawSvg(svg, new(Half, 0F, Side, Side));
        _ = PdfComponentCanvas.MeasureText(font, Half, "Drawn");
        if (shape == Shapes - 1)
        {
            throw new InvalidOperationException("Cannot draw.");
        }
    }
}
