// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks margins in physical points and makes sure that a refused batch leaves every page unchanged.</summary>
public sealed class CropMarginsFuzzTests
{
    /// <summary>The degrees in a quarter turn.</summary>
    private const int Quarter = 90;

    /// <summary>A power-of-two user unit keeps the generated coordinates exact.</summary>
    private const int Unit = 2;

    /// <summary>The number of generated documents.</summary>
    private const int Samples = 24;

    /// <summary>At all four rotations, an inset removes the stated number of physical points from the appropriate edge.</summary>
    [Test]
    public void MarginsApplyInDisplayedPoints() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, asymmetric) =>
        {
            using var doc = StructureDocuments.OpenPage(string.Empty, string.Create(CultureInfo.InvariantCulture, $"/UserUnit {Unit} /Rotate {seed * Quarter} /CropBox [5 5 95 85]"));
            var page = PdfDocumentPages.GetPage(doc, 0);
            var original = page.ToPhysicalRectangle(page.CropBox);
            CropMargins[] margins = [new(1, 0, 0, 0), new(0, 1, 0, 0), new(0, 0, 1, 0), new(0, 0, 0, 1), new(1, asymmetric ? Unit : 1, 1, 1)];
            foreach (var margin in margins)
            {
                var actual = page.ToPhysicalRectangle(margin.ApplyTo(page));
                var expected = new PdfRectangle(original.Left + margin.Left, original.Bottom + margin.Top, original.Right - margin.Right, original.Top - margin.Bottom);
                if (actual != expected)
                {
                    return false;
                }
            }

            return default(CropMargins).ApplyTo(page) == page.MediaBox;
        });

    /// <summary>A margin that fits the first page but not the second cannot leave the first cropped in a caller-owned edit.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task RefusedBatchDoesNotPublishTheFirstPage() =>
        Gen.Select(Gen.Bool, Gen.Byte).SampleAsync(
            static async (horizontal, extra) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                PdfBlankPages.InsertPage(doc, 1, 1, 1);
                var original = PdfDocumentPages.GetPage(doc, 0).CropBox;
                using var edit = PdfDocumentEditing.BeginEdit(doc, "Crop both pages");
                var remove = extra + 1;
                await Assert.That(() => PdfDocumentPageOperations.CropPages(doc, [0, 1], horizontal ? remove : 0, horizontal ? 0 : remove, 0, 0)).Throws<ArgumentOutOfRangeException>();
                await Assert.That(() => PdfDocumentPageOperations.CropPages(doc, [0], horizontal ? -1 : float.NaN, 0, 0, 0)).Throws<ArgumentOutOfRangeException>();
                edit.Commit();
                using var saved = PdfDocumentReader.Open(FormDesignDocuments.SaveCompact(doc), null);
                await Assert.That(PdfDocumentPages.GetPage(saved, 0).CropBox).IsEqualTo(original);
            },
            iter: Samples);
}
