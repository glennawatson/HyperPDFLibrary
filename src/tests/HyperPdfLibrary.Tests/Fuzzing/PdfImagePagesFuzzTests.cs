// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the size, pixel order and placement of inserted image pages.</summary>
public sealed class PdfImagePagesFuzzTests
{
    /// <summary>The number of points to add on each side of a pixel-sized image.</summary>
    private const int Border = 2;

    /// <summary>One opaque BGRA pixel for operations that do not depend on colour.</summary>
    private static readonly byte[] Black = [0, 0, 0, byte.MaxValue];

    /// <summary>Inserting with either placement policy preserves the image and the size of the sheet.</summary>
    [Test]
    public void ImagePagesKeepTheirPixelsAndDimensions() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (channel, paper, insertFirst) =>
        {
            var image = new PdfPageImage(new byte[] { channel, 0, 1, byte.MaxValue }, 1, 1);
            var options = paper ? new PdfImagePageOptions { PaperWidth = Border + 1, PaperHeight = Border + 1, Margin = 1 } : PdfImagePageOptions.Default;
            using var document = PdfDocumentReader.Open(PdfImagePages.CreateDocument([image], options, CancellationToken.None), null);
            var index = insertFirst ? 0 : 1;
            PdfImagePages.InsertPage(document, index, image, options);
            var page = PdfDocumentPages.GetPage(document, index);
            var stream = page.Resources!.GetDictionary(KnownName.XObject)!.GetStream(document.Objects.Names.Intern("Im0"u8))!;
            return document.PageCount == Border && Math.Abs(page.Width - (paper ? Border + 1 : 1)) < float.Epsilon && Math.Abs(page.Width - page.Height) < float.Epsilon
                && stream.DecodeToArray().AsSpan().SequenceEqual((ReadOnlySpan<byte>)[1, 0, channel]);
        });

    /// <summary>Cancellation before inserting a page leaves the document unchanged.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task AsyncInsertionHonorsCancellation() =>
        Gen.Bool.SampleAsync(static async cancel =>
        {
            using var document = FormDesignDocuments.OpenPlain(1);
            var image = new PdfPageImage(Black, 1, 1);
            using var budget = FuzzInputs.Budget();
            if (cancel)
            {
                await budget.CancelAsync();
                await Assert.That(async () => await PdfImagePages.InsertPageAsync(document, 0, image, PdfImagePageOptions.Default, budget.Token)).Throws<OperationCanceledException>();
            }
            else
            {
                await PdfImagePages.InsertPageAsync(document, 0, image, PdfImagePageOptions.Default, budget.Token);
            }

            await Assert.That(document.PageCount).IsEqualTo(cancel ? 1 : Border);
        });

    /// <summary>Nonfinite values, unusable dimensions and scales outside PDF coordinate range cannot change a page tree.</summary>
    [Test]
    public void InvalidLayoutLeavesNoEdits() =>
        Gen.Bool.Sample(static horizontal =>
        {
            using var document = FormDesignDocuments.OpenPlain(1);
            var image = new PdfPageImage(Black, 1, 1);
            _ = Assert.Throws<ArgumentException>(static () => PdfImagePages.CreateDocument([], PdfImagePageOptions.Default, CancellationToken.None));
            foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, -1F, 0F })
            {
                var paper = horizontal ? new PdfImagePageOptions { PaperWidth = invalid, PaperHeight = 1 } : new PdfImagePageOptions { PaperHeight = invalid, PaperWidth = 1 };
                _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfImagePages.InsertPage(document, 0, image, paper));
                _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfImagePages.InsertPage(document, 0, image, new() { Dpi = invalid }));
            }

            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfImagePages.InsertPage(document, 0, image, new() { Dpi = float.Epsilon }));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfImagePages.InsertPage(document, 0, image, new() { Margin = float.NaN }));
            return document.PageCount == 1 && !StoreEditing.HasEdits(document.Objects);
        });
}
