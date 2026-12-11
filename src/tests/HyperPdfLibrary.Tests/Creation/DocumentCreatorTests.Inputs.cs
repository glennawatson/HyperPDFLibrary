// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Export;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>Checks the less common ways of adding to a created document: picture files, fallback fonts, copied pages, files and saving.</summary>
public sealed partial class DocumentCreatorTests
{
    /// <summary>The quality of the test JPEG.</summary>
    private const int JpegQuality = 90;

    /// <summary>A JPEG file keeps its bytes and another picture file is decoded, both to images of the picture's size.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PictureFilesBecomeImages()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var jpeg = RasterTestPixels.SolidJpeg(ImageSize, Bright, Dark, Dark, JpegQuality, CancellationToken.None);
        var pixels = new byte[ImageSize * ImageSize * BgraBytes];
        Array.Fill(pixels, (byte)Bright);
        var png = PdfRasterFiles.EncodePremultipliedBgra(pixels, ImageSize, ImageSize, ImageSize * BgraBytes, CancellationToken.None);

        var fromJpeg = creator.AddImageFile(jpeg, CancellationToken.None);
        var fromPng = creator.AddImageFile(png, CancellationToken.None);

        await Assert.That(fromJpeg.Width).IsEqualTo(ImageSize);
        await Assert.That(fromPng.Width).IsEqualTo(ImageSize);
    }

    /// <summary>A font embedded with the default fallbacks lists them, and an emoji face has no bold or italic of its own.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FontsCanTakeTheDefaultFallbacks()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);

        var font = creator.EmbedFontWithDefaultFallbacks(PdfBundledFonts.OpenOrThrow(PdfBundledFontFamily.Sans, false, false));
        var emoji = creator.EmbedBundledFont(PdfBundledFontFamily.Emoji, true, true);

        await Assert.That(font.Fallbacks.Count).IsGreaterThan(0);
        await Assert.That(creator.EmbedBundledFont(PdfBundledFontFamily.Emoji, false, false)).IsSameReferenceAs(emoji);
    }

    /// <summary>A page imported twice as a form is one form, and a page copied asynchronously joins the document.</summary>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task ImportedPagesAreShared(CancellationToken cancellationToken)
    {
        var source = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        using (var canvas = source.BeginPage(PageWidth, PageHeight))
        {
            _ = canvas.Finish();
        }

        using var original = PdfDocumentReader.Open(source.ToArray(), null);
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);

        var first = creator.ImportPageAsForm(original, 0);
        var second = creator.ImportPageAsForm(original, 0);
        _ = await creator.AddPageAsync(original, 0, cancellationToken);

        await Assert.That(second).IsSameReferenceAs(first);
        await Assert.That(creator.PageCount).IsEqualTo(1);
    }

    /// <summary>Files with the same name are all kept, under names made different, and an empty flow adds no pages.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FilesWithTheSameNameAreAllKept()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var spec = new PdfAttachmentSpec("data.csv", "a,b"u8.ToArray()) { MimeType = "text/csv" };
        _ = creator.AddAssociatedFile(spec);
        _ = creator.AddAssociatedFile(spec);
        _ = creator.AddAssociatedFile(spec);

        var flowPages = creator.AddFlow([], CancellationToken.None);
        await using var stream = new MemoryStream();
        _ = creator.Save(stream);
        using var document = PdfDocumentReader.Open(stream.ToArray(), null);

        await Assert.That(flowPages).IsEqualTo(0);
        await Assert.That(PdfDocumentAttachments.GetAttachments(document).Select(static a => a.Key)).IsEquivalentTo(["data.csv", "data.csv (2)", "data.csv (3)"]);
    }

    /// <summary>A tagged document with a figure that has no description does not claim PDF/UA, and says why.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FiguresWithoutDescriptionsStopThePdfUaClaim()
    {
        var creator = new PdfDocumentCreator(new() { Tagged = true, Title = Title, Language = "en", UaClaim = PdfUaConformance.Part1 });
        _ = creator.Tags!.AddElement(creator.Tags.Root, "Figure");

        var report = creator.Finish();

        await Assert.That(report.ClaimsPdfUa).IsFalse();
        await Assert.That(Array.Exists(report.Notes, static n => n.Contains("description", StringComparison.Ordinal))).IsTrue();
    }

    /// <summary>A document that is not tagged does not claim PDF/UA, and says why.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UntaggedDocumentsDoNotClaimPdfUa()
    {
        var report = new PdfDocumentCreator(new() { Title = Title, Language = "en", UaClaim = PdfUaConformance.Part1 }).Finish();

        await Assert.That(report.ClaimsPdfUa).IsFalse();
        await Assert.That(Array.Exists(report.Notes, static n => n.Contains("not tagged", StringComparison.Ordinal))).IsTrue();
    }

    /// <summary>Saving to no stream is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SavingToNoStreamIsRefused() =>
        await Assert.That(static () => new PdfDocumentCreator(PdfDocumentCreatorOptions.Default).Save(null!)).Throws<ArgumentNullException>();
}
