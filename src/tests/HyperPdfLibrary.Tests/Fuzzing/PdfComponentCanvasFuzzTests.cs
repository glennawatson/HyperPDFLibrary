// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.Composition;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that recorded drawing commands retain their geometry and write the expected page objects.</summary>
public sealed class PdfComponentCanvasFuzzTests
{
    /// <summary>The side of the page in points.</summary>
    private const int PageSize = 320;

    /// <summary>The side of the shapes and the point size of the text.</summary>
    private const int Side = 12;

    /// <summary>The number of source files rendered per property run.</summary>
    private const int Samples = 24;

    /// <summary>Tolerance in points for the computed drawing bounds.</summary>
    private const float Tolerance = 0.0001F;

    /// <summary>Each drawing lands at its offset, and editing the path after recording it does not change the drawing.</summary>
    [Test]
    public void WrittenPageContainsRecordedObjects() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Char['A', 'Z']).Sample(
            static (offset, fill, stroke, letter) =>
            {
                var creator = CompositionKit.CreateCreator(false);
                var family = PdfFontFamily.FromBundled(creator, PdfBundledFontFamily.Sans);
                var styles = PdfStyleSheet.CreateDefault(family, Side);
                var canvas = new PdfComponentCanvas(Side, Side, styles, null, PdfArtifactKind.Layout);
                var box = new PdfCanvasBox(0, 0, Side, Side);
                var pen = PdfPen.Black(1);
                var path = new PdfComponentPath().Ellipse(0, 0, Side, Side);
                var text = letter.ToString();
                canvas.FillRectangle(box, PdfCanvasColor.White);
                canvas.StrokeLine(pen, Side, Side, 0, 0);
                canvas.DrawPath(path, fill ? PdfCanvasColor.Black : null, stroke ? pen : null);
                _ = path.LineTo(PageSize, PageSize);
                canvas.DrawPath(new(), null, null);
                canvas.DrawText(family.Regular, Side, PdfCanvasColor.Black, 0, Side, text);
                canvas.DrawText(family.Regular, Side, PdfCanvasColor.Black, 0, Side, string.Empty);
                var image = creator.AddRaster(new(PdfRasterFormat.Gray8, 1, 1, new byte[] { offset }), PdfImageOptions.Default, CancellationToken.None);
                canvas.DrawImage(image, box);
                canvas.DrawSvg(PdfSvgImage.Parse("""<svg width="1" height="1"><rect width="1" height="1"/></svg>"""), box);
                var recorded = canvas.Commands.OfType<PathCommand>().First();
                if (Math.Abs(recorded.Low + Side) > Tolerance || Math.Abs(recorded.High - Side) > Tolerance || recorded.Path.Count != path.Count - 1)
                {
                    return false;
                }

                var page = creator.BeginPage(PageSize, PageSize);
                try
                {
                    var state = new RenderState(creator);
                    foreach (var command in canvas.Commands)
                    {
                        var placed = command.Offset(offset, offset);
                        placed.Write(ref page, state);
                    }

                    _ = page.Finish();
                }
                finally
                {
                    page.Dispose();
                }

                using var document = PdfDocumentReader.Open(creator.ToArray(), null);
                var objects = PdfDocumentPageContent.GetPageContent(document, 0).Objects;
                const int FixedPaths = 2;
                const int Commands = 7;
                return Math.Abs(canvas.Width - Side) < Tolerance && Math.Abs(canvas.Height - Side) < Tolerance && ReferenceEquals(canvas.Styles, styles) && canvas.Count == Commands
                    && Math.Abs(PdfComponentCanvas.MeasureText(family.Regular, Side, text) - family.Regular.Measure(text, Side)) < Tolerance
                    && objects.OfType<PdfImageObject>().Count() == 1 && objects.OfType<PdfFormObject>().Count() == 1
                    && objects.OfType<PdfPathObject>().Count() == FixedPaths + (fill || stroke ? 1 : 0)
                    && PdfDocumentText.GetTextPage(document, 0).Text.Trim() == text;
            },
            iter: Samples);
}
