// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Tests.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Draws generated text boxes and shapes on a canvas.</summary>
public sealed class PdfCanvasTextBoxFuzzTests
{
    /// <summary>The number of generated boxes.</summary>
    private const int Samples = 400;

    /// <summary>The page side.</summary>
    private const int Page = 200;

    /// <summary>The most words in a box.</summary>
    private const int MostWords = 24;

    /// <summary>The largest font size.</summary>
    private const int LargestSize = 30;

    /// <summary>The fewest points of a shape.</summary>
    private const int FewestPoints = 2;

    /// <summary>The words drawn, with spaces and every kind of line break.</summary>
    private static readonly string[] Words = ["word", "a", "justified", "line", string.Empty, "break\n", "\r\n", "old\r", " gap ", "unbrokenandoverlongword"];

    /// <summary>A text box draws no more than the text it was given, in every colour, alignment and decoration.</summary>
    /// <param name="cancellationToken">Cancels saving.</param>
    [Test]
    public void TextBoxesDrawWhatFits(CancellationToken cancellationToken)
    {
        var format = Gen.Select(
            Gen.Enum<PdfTextAlignment>(),
            Gen.Enum<PdfVerticalAlignment>(),
            Gen.Bool,
            Gen.Bool,
            Gen.Bool,
            static (alignment, vertical, wrap, underline, strikeout) =>
                new PdfTextFormat { Alignment = alignment, Vertical = vertical, Wrap = wrap, Underline = underline, Strikeout = strikeout });
        var box = Gen.Select(Gen.Int[1, Page], Gen.Int[1, Page], static (width, height) => new PdfCanvasBox(0, 0, width, height));
        var words = Gen.Int[0, Words.Length - 1].Array[0, MostWords];
        Gen.Select(format, box, words, Gen.Int[1, LargestSize], Gen.Enum<PdfColorKind>()).Sample(
            (chosen, area, picked, size, kind) => Draws(chosen, area, string.Join(' ', picked.Select(static index => Words[index])), size, kind, cancellationToken),
            iter: Samples);
    }

    /// <summary>Shapes need enough points, colours come from RGB, and a fill or an outline can be asked for alone.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ShapesNeedEnoughPoints()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var canvas = creator.BeginPage(Page, Page);
        var pen = new PdfPen(PdfCanvasColor.FromRgb(PdfRgbColor.Black), 1);
        canvas.DrawRectangle(PdfShapeStyle.Outlined(pen), 0, 0, Page, Page);
        canvas.DrawRectangle(PdfShapeStyle.Filled(PdfCanvasColor.Cmyk(0, 0, 0, 1)), 0, 0, Page, Page);
        var few = new PdfPoint[FewestPoints - 1];
        var polygon = Refuses(ref canvas, pen, few, false);
        var curve = Refuses(ref canvas, pen, few, true);

        await Assert.That(polygon).IsTrue();
        await Assert.That(curve).IsTrue();
    }

    /// <summary>A colour level is accepted only from zero to one.</summary>
    [Test]
    public void ColourLevelsAreChecked() =>
        Gen.OneOf(Gen.Single[-FewestPoints, FewestPoints], Gen.Const(float.NaN)).Sample(static level =>
        {
            try
            {
                _ = PdfCanvasColor.Gray(level);
                return level is >= 0 and <= 1;
            }
            catch (ArgumentOutOfRangeException)
            {
                return level is not (>= 0 and <= 1);
            }
        });

    /// <summary>Every shape, clip and transform is drawn with every mix of fill and outline.</summary>
    [Test]
    public void ShapesAreWritten()
    {
        var level = Gen.Int[0, 1].Select(static value => (float)value);
        var color = Gen.Select(Gen.Int[0, FewestPoints], level, static (kind, value) => kind switch
        {
            0 => PdfCanvasColor.Gray(value),
            1 => PdfCanvasColor.Rgb(value, 0, value),
            _ => PdfCanvasColor.Cmyk(value, 0, value, 0),
        });
        var pen = Gen.Select(
            color,
            Gen.Int[1, FewestPoints],
            Gen.Enum<PdfLineCap>(),
            Gen.Enum<PdfLineJoin>(),
            Gen.Bool,
            static (stroke, width, cap, join, dashed) => new PdfPen(stroke, width) { Cap = cap, Join = join, Dash = dashed ? new float[] { width, width } : default, MiterLimit = width });
        var style = Gen.Select(color, pen, Gen.Bool, Gen.Bool, static (fill, outline, filled, outlined) => new PdfShapeStyle(filled ? fill : null, outlined ? outline : null));
        var coordinate = Gen.Int[-Page, Page].Select(static value => (float)value);
        var points = Gen.Select(coordinate, coordinate, static (x, y) => new PdfPoint(x, y)).Array[FewestPoints, MostWords];
        Gen.Select(style, pen, points, coordinate.Array[FewestPoints * FewestPoints], Gen.Bool).Sample(
            static (chosen, outline, path, numbers, wide) => Shapes(in chosen, outline, path, numbers, wide),
            iter: Samples);
    }

    /// <summary>Draws one of every shape.</summary>
    /// <param name="style">The fill and outline.</param>
    /// <param name="pen">The pen of open shapes.</param>
    /// <param name="points">The points of paths.</param>
    /// <param name="numbers">Two positions and two sizes or angles.</param>
    /// <param name="wide">Whether arcs sweep more than a full turn.</param>
    /// <returns><see langword="true"/> when the page saves.</returns>
    private static bool Shapes(in PdfShapeStyle style, PdfPen pen, PdfPoint[] points, float[] numbers, bool wide)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var canvas = creator.BeginPage(Page, Page);
        var (x, y, width, height) = new ShapeNumbers(numbers[0], numbers[1], numbers[FewestPoints], numbers[^1]);
        canvas.SaveState();
        canvas.Translate(x, y);
        canvas.Scale(1, 1);
        canvas.Rotate(width);
        canvas.Skew(1, 1);
        canvas.Transform(1, 0, 0, 1, x, y);
        canvas.ClipRectangle(x, y, width, height);
        canvas.ClipRoundedRectangle(x, y, width, height, LargestSize);
        canvas.ClipEllipse(x, y, width, height);
        canvas.ClipPolygon(points);
        canvas.DrawRectangle(PdfShapeStyle.Outlined(PdfPen.Black(1)), x, y, width, height);
        canvas.DrawRectangle(style, x, y, width, height);
        canvas.DrawRoundedRectangle(style, x, y, width, height, Math.Abs(x));
        canvas.DrawEllipse(style, x, y, width, height);
        canvas.DrawArc(pen, x, y, width, height, x, wide ? Page * FewestPoints * FewestPoints : y);
        canvas.DrawPie(style, x, y, width, height, y, wide ? -Page * FewestPoints * FewestPoints : x);
        canvas.DrawPolygon(style, points);
        canvas.DrawPolyline(pen, points);
        canvas.DrawCurve(pen, points);
        canvas.DrawCurve(pen, points, 0);
        canvas.DrawClosedCurve(style, points, 1);
        canvas.RestoreState();
        _ = canvas.Finish();
        using var reopened = PdfDocumentReader.Open(creator.ToArray(), null);
        return reopened.PageCount == 1;
    }

    /// <summary>Tries a shape with too few points.</summary>
    /// <param name="canvas">The canvas.</param>
    /// <param name="pen">The pen.</param>
    /// <param name="points">The points.</param>
    /// <param name="curve">Whether to draw a curve instead of a polyline.</param>
    /// <returns><see langword="true"/> when refused.</returns>
    private static bool Refuses(ref PdfPageCanvas canvas, PdfPen pen, PdfPoint[] points, bool curve)
    {
        try
        {
            if (curve)
            {
                canvas.DrawCurve(pen, points);
            }
            else
            {
                canvas.DrawPolyline(pen, points);
            }

            return false;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    /// <summary>Draws one text box and one aligned line.</summary>
    /// <param name="format">The layout.</param>
    /// <param name="box">The box.</param>
    /// <param name="text">The text.</param>
    /// <param name="size">The font size.</param>
    /// <param name="kind">The colour model.</param>
    /// <param name="cancellationToken">Cancels saving.</param>
    /// <returns><see langword="true"/> when the result is acceptable.</returns>
    private static bool Draws(PdfTextFormat format, PdfCanvasBox box, string text, int size, PdfColorKind kind, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var font = creator.EmbedFont(CreationTestKit.OpenFont());
        var color = kind switch
        {
            PdfColorKind.Rgb => PdfCanvasColor.Rgb(0, 1, 0),
            PdfColorKind.Cmyk => PdfCanvasColor.Cmyk(1, 0, 0, 0),
            _ => PdfCanvasColor.White,
        };
        var style = new PdfTextStyle(font, size, color) { Format = format };
        var canvas = creator.BeginPage(Page, Page);
        var drawn = canvas.DrawTextBox(style, box, text);
        var refused = false;
        try
        {
            canvas.DrawAlignedText(style, box, text);
        }
        catch (ArgumentException)
        {
            refused = true;
        }

        canvas.DrawRectangle(PdfShapeStyle.Outlined(new(color, 1)), box.X, box.Y, box.Width, box.Height);
        _ = canvas.Finish();
        using var reopened = PdfDocumentReader.Open(creator.ToArray(), null);
        return drawn >= 0 && drawn <= text.Length && refused == (text.AsSpan().IndexOfAny('\r', '\n') >= 0) && reopened.PageCount == 1;
    }

    /// <summary>The position and size of a shape.</summary>
    /// <param name="X">The left.</param>
    /// <param name="Y">The bottom.</param>
    /// <param name="Width">The width.</param>
    /// <param name="Height">The height.</param>
    private sealed record ShapeNumbers(float X, float Y, float Width, float Height);
}
