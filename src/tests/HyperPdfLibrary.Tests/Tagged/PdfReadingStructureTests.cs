// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Tagged;

/// <summary>Checks reading a page's structure with a host recogniser.</summary>
public sealed class PdfReadingStructureTests
{
    /// <summary>The side of the test page and its image.</summary>
    private const int Side = 100;

    /// <summary>The grey of the test image.</summary>
    private const byte Gray = 200;

    /// <summary>An image-only page whose recogniser finds no words is kept as read, still needing recognition.</summary>
    /// <param name="empty">Whether the recogniser gives an empty list rather than none.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PagesWithNoRecognisedWordsAreKept(bool empty)
    {
        var creator = new PdfDocumentCreator(new());
        var pixels = new byte[Side * Side];
        Array.Fill(pixels, Gray);
        var image = creator.AddRaster(new(PdfRasterFormat.Gray8, Side, Side, pixels), PdfImageOptions.Default, CancellationToken.None);
        using (var canvas = creator.BeginPage(Side, Side))
        {
            canvas.DrawImage(image, 0F, 0F, Side, Side);
            _ = canvas.Finish();
        }

        using var document = PdfDocumentReader.Open(creator.ToArray(), null);
        IReadOnlyList<PdfOcrWord>? words = empty ? [] : null;

        var page = await PdfReadingStructure.ReadAsync(document, 0, (_, _) => ValueTask.FromResult(words), CancellationToken.None);

        await Assert.That(page.Origin).IsNotEqualTo(PdfNodeOrigin.Ocr);
        await Assert.That(page.NeedsTextRecognition).IsTrue();
    }
}
