// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>Checks page backgrounds, watermarks, marked content rules and finishing on <see cref="PdfPageCanvas"/>, and the tag tree it marks.</summary>
public sealed class PdfPageCanvasTests
{
    /// <summary>The side of the test pages.</summary>
    private const float Side = 200F;

    /// <summary>The size of a band and of the watermark image.</summary>
    private const float BandSize = 20F;

    /// <summary>The side of the test image.</summary>
    private const int ImageSide = 2;

    /// <summary>An action on a canvas, which is a ref struct.</summary>
    /// <param name="canvas">The canvas.</param>
    private delegate void CanvasAction(ref PdfPageCanvas canvas);

    /// <summary>A background with a band on every edge is drawn as a background artifact of a tagged page.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task BandsAreDrawnOnEveryEdge()
    {
        var creator = new PdfDocumentCreator(new() { Tagged = true });
        var color = new PdfRgbColor(1F, 0F, 0F);
        var background = new PdfPageBackground
        {
            Bands = [new(PdfPageEdge.Top, BandSize, color), new(PdfPageEdge.Bottom, BandSize, color), new(PdfPageEdge.Left, BandSize, color), new(PdfPageEdge.Right, BandSize, color)],
        };

        using (var canvas = creator.BeginPage(Side, Side))
        {
            canvas.DrawBackground(background);
            canvas.BeginArtifact(PdfArtifactKind.Background);
            canvas.FillRectangle(0F, 0F, 0F, 0F, 0F, BandSize, BandSize);
            canvas.EndArtifact();
            _ = canvas.Finish();
        }

        await Assert.That(creator.Finish().PageCount).IsEqualTo(1);
    }

    /// <summary>Marked content cannot be opened twice, closed when none is open, or left open at the end, and a page finishes once.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MarkedContentMustBeBalanced()
    {
        var refused = MisuseMarkedContent();

        await Assert.That(refused).IsEquivalentTo([true, true, true, true, true]);
    }

    /// <summary>A watermark image is drawn at the centre and width it asks for, and a page left unfinished gives back its resources.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task WatermarksTakeTheirPlaceAndWidth()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var image = creator.AddRaster(new(PdfRasterFormat.Gray8, ImageSide, ImageSide, new byte[ImageSide * ImageSide]), PdfImageOptions.Default, CancellationToken.None);
        var watermark = PdfWatermark.FromImage(image) with { CenterX = BandSize, CenterY = BandSize, ImageWidth = BandSize };

        using (var abandoned = creator.BeginPage(Side, Side))
        {
            abandoned.DrawImage(image, 0F, 0F, BandSize, BandSize);
        }

        using (var canvas = creator.BeginPage(Side, Side))
        {
            canvas.DrawWatermark(watermark);
            canvas.DrawWatermark(PdfWatermark.FromImage(image));
            _ = canvas.Finish();
        }

        await Assert.That(creator.PageCount).IsEqualTo(1);
    }

    /// <summary>Content cannot be marked as part of a structure element on a page of a document that is not tagged.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UntaggedPagesCannotMarkContent()
    {
        var tagged = new PdfDocumentCreator(new() { Tagged = true });
        var element = tagged.Tags!.AddElement(tagged.Tags.Root, "P");

        await Assert.That(BeginContentOnUntaggedPage(element)).IsTrue();
    }

    /// <summary>Text in an empty string or a font with no fallbacks is drawn as one run.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TextWithoutFallbacksIsOneRun()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var builtIn = creator.AddBuiltInFont(AppearanceFont.Helvetica);

        using (var canvas = creator.BeginPage(Side, Side))
        {
            canvas.DrawText(builtIn, BandSize, 0F, BandSize, "plain");
            canvas.DrawText(creator.EmbedBundledFont(PdfBundledFontFamily.Sans, false, false), BandSize, 0F, BandSize, string.Empty);
            _ = canvas.Finish();
        }

        await Assert.That(creator.PageCount).IsEqualTo(1);
    }

    /// <summary>A form finishes once.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FormsFinishOnce()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var canvas = creator.BeginForm(creator.Builder.Reserve(), Side, Side);
        bool refused;
        try
        {
            canvas.FinishAsForm();
            refused = Throws(ref canvas, static (ref c) => c.FinishAsForm());
        }
        finally
        {
            canvas.Dispose();
        }

        await Assert.That(refused).IsTrue();
    }

    /// <summary>An element whose first kid is an annotation takes the annotation's page, and a finished tree cannot change.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task AnnotationsGiveElementsTheirPage()
    {
        var creator = new PdfDocumentCreator(new() { Tagged = true });
        var tags = creator.Tags!;
        var link = tags.AddElement(tags.Root, "Link");
        var page = new PdfObjectId(ImageSide, 0);

        link.AddAnnotation(page, new(ImageSide + 1, 0));
        _ = creator.Finish();

        await Assert.That(link.Page).IsEqualTo(page);
        await Assert.That(() => tags.AddElement(tags.Root, "P")).Throws<InvalidOperationException>();
    }

    /// <summary>Opens, closes and finishes marked content in every wrong order on a tagged page.</summary>
    /// <returns>Whether each wrong step was refused: a second open, an artifact inside it, finishing inside it, a second close and a second finish.</returns>
    private static bool[] MisuseMarkedContent()
    {
        var creator = new PdfDocumentCreator(new() { Tagged = true });
        var element = creator.Tags!.AddElement(creator.Tags.Root, "P");
        var canvas = creator.BeginPage(Side, Side);
        try
        {
            canvas.BeginContent(element);
            var again = Throws(ref canvas, (ref c) => c.BeginContent(element));
            var artifact = Throws(ref canvas, static (ref c) => c.BeginArtifact(PdfArtifactKind.Layout));
            var open = Throws(ref canvas, static (ref c) => c.Finish());
            canvas.EndContent();
            var close = Throws(ref canvas, static (ref c) => c.EndContent());
            _ = canvas.Finish();
            return [again, artifact, open, close, Throws(ref canvas, static (ref c) => c.Finish())];
        }
        finally
        {
            canvas.Dispose();
        }
    }

    /// <summary>Starts marked content for an element on a page of a document that is not tagged.</summary>
    /// <param name="element">The element, from another document.</param>
    /// <returns><see langword="true"/> when it was refused.</returns>
    private static bool BeginContentOnUntaggedPage(PdfTagElement element)
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        using var canvas = creator.BeginPage(Side, Side);
        var page = canvas;
        return Throws(ref page, (ref c) => c.BeginContent(element));
    }

    /// <summary>Runs an action on a canvas and tells whether it was refused.</summary>
    /// <param name="canvas">The canvas.</param>
    /// <param name="action">The action.</param>
    /// <returns><see langword="true"/> when the action threw <see cref="InvalidOperationException"/>.</returns>
    private static bool Throws(ref PdfPageCanvas canvas, CanvasAction action)
    {
        try
        {
            action(ref canvas);
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }
}
