// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks normalized page boundaries, inherited defaults and PDF/A size restrictions.</summary>
public sealed class PdfDocumentPageBoxesFuzzTests
{
    /// <summary>The number of generated documents.</summary>
    private const int Samples = 32;

    /// <summary>A side longer than the limit for a PDF/A page.</summary>
    private const int Oversize = 14_401;

    /// <summary>Each optional box is clipped to the media and can be cleared again.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task SettingAndClearingBoxesPreservesTheMediaBoundary() =>
        Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(
            static async (extra, backward) =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                var media = new PdfRectangle(0, 0, extra + 1, extra + 1);
                await Assert.That(await PdfDocumentPageBoxes.SetBoxAsync(doc, 0, PdfPageBox.Media, media, budget.Token)).IsEqualTo(media);
                foreach (var kind in Enum.GetValues<PdfPageBox>())
                {
                    if (kind == PdfPageBox.Media)
                    {
                        continue;
                    }

                    var bounds = backward ? new PdfRectangle(1, 1, -1, -1) : new PdfRectangle(-1, -1, 1, 1);
                    var written = PdfDocumentPageBoxes.SetBox(doc, 0, kind, bounds);
                    await Assert.That(written).IsEqualTo(new(0, 0, 1, 1));
                    await Assert.That(PdfDocumentPages.GetPage(doc, 0).GetBox(kind)).IsEqualTo(written);
                    await PdfDocumentPageBoxes.ClearBoxAsync(doc, 0, kind, budget.Token);
                    await Assert.That(PdfDocumentPages.GetPage(doc, 0).GetBox(kind)).IsEqualTo(media);
                }

                await Assert.That(() => PdfDocumentPageBoxes.ClearBox(doc, 0, PdfPageBox.Media)).Throws<ArgumentException>();
                await Assert.That(() => PdfDocumentPageBoxes.ClearBox(doc, 0, (PdfPageBox)(-1))).Throws<ArgumentOutOfRangeException>();
                await Assert.That(() => PdfDocumentPageBoxes.SetBox(doc, 0, PdfPageBox.Trim, default)).Throws<ArgumentException>();
            },
            iter: Samples);

    /// <summary>The same width and height limits apply when creating a blank page or changing the dimensions of an existing one.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task NewPagesCannotBypassArchivalLimits() =>
        Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(
            static async (extra, insertFirst) =>
            {
                const int part = 2;
                const int minimum = 3;
                var pdf = ConformancePdf.Page();
                ConformancePdf.Claim(pdf, part, "B", null);
                using var doc = PdfDocumentReader.Open(pdf.ToBytes(), null);
                var index = insertFirst ? 0 : doc.PageCount;
                var side = minimum + extra;
                PdfRectangle[] invalid = [new(0, 0, 1, side), new(0, 0, side, 1), new(0, 0, Oversize, side), new(0, 0, side, Oversize)];
                foreach (var box in invalid)
                {
                    await Assert.That(() => PdfDocumentPageBoxes.SetBox(doc, 0, PdfPageBox.Media, box)).Throws<ArgumentException>();
                    await Assert.That(() => PdfBlankPages.InsertPage(doc, index, box.Width, box.Height)).Throws<ArgumentException>();
                }

                await Assert.That(() => PdfBlankPages.InsertPage(doc, index, 0, side)).Throws<ArgumentOutOfRangeException>();
                await Assert.That(() => PdfBlankPages.InsertPage(doc, index, side, float.NaN)).Throws<ArgumentOutOfRangeException>();
                PdfBlankPages.InsertPage(doc, index, side, side);
                using var saved = PdfDocumentReader.Open(FormDesignDocuments.SaveCompact(doc), null);
                var blank = PdfDocumentPages.GetPage(saved, index);
                await Assert.That(blank.MediaBox).IsEqualTo(new(0, 0, side, side));
                await Assert.That(blank.Resources).IsNotNull();
                await Assert.That(PdfDocumentEditing.Undo(doc)).IsTrue();
                await Assert.That(doc.PageCount).IsEqualTo(1);
            },
            iter: Samples);
}
