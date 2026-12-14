// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Editing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks page moves and copies against an independent ordered list of page texts.</summary>
public sealed class PdfDocumentPageOperationsFuzzTests
{
    /// <summary>The number of pages to start with in a flat document.</summary>
    private const int Pages = 4;

    /// <summary>The number of generated edit sequences.</summary>
    private const int Samples = 20;

    /// <summary>A quarter turn in degrees.</summary>
    private const int Quarter = 90;

    /// <summary>The size of the square page used for direct page edits.</summary>
    private const int Edge = 100;

    /// <summary>Direct leaves support crop and rotation together. Writing them gives every edited leaf a stable page reference.</summary>
    [Test]
    public void DirectPagesKeepTheirGeometryThroughEdits() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (rotateFirst, extent) =>
        {
            const string page = "<< /Type /Page /MediaBox [0 0 100 100] >>";
            using var doc = PdfDocumentReader.Open(MiniPdf.Build("<< /Type /Catalog /Pages 2 0 R >>", $"<< /Type /Pages /Kids [{page} {page}] /Count 2 >>"), null);
            var inset = 1 + (extent % (Edge / Pages));
            if (rotateFirst)
            {
                PdfDocumentPageOperations.RotatePages(doc, [0, 1], Quarter);
            }

            PdfDocumentPageOperations.CropPages(doc, [0, 1, 1], inset, inset, inset, inset);
            var first = PdfDocumentPages.GetPage(doc, 0);
            var second = PdfDocumentPages.GetPage(doc, 1);
            var expected = new PdfRectangle(inset, inset, Edge - inset, Edge - inset);
            if (!first.Id.IsValid || !second.Id.IsValid || first.Id == second.Id || first.CropBox != expected || second.CropBox != expected)
            {
                return false;
            }

            PdfDocumentPageOperations.SetRotation(doc, 0, -Quarter);
            PdfDocumentPageOperations.CropPages(doc, [1], 0, 0, 0, 0);
            return PdfDocumentPages.GetPage(doc, 0).Rotation == (Pages - 1) * Quarter && PdfDocumentPages.GetPage(doc, 1).CropBox == second.MediaBox;
        });

    /// <summary>Page copies carry source labels and give otherwise unlabelled inserted pages the preceding label style.</summary>
    [Test]
    public void DirectSourcePagesCarryOrContinueLabels() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (sourceHasLabels, atStart, targetHasLabels) =>
        {
            const string label = "/PageLabels << /Nums [0 << /S /D /P (B) /St 4 >>] >>";
            const string catalog = "<< /Type /Catalog /Pages 2 0 R";
            const string page = "<< /Type /Page /MediaBox [0 0 20 20] >>";
            using var source = PdfDocumentReader.Open(MiniPdf.Build($"{catalog} {(sourceHasLabels ? label : string.Empty)} >>", $"<< /Type /Pages /Count 1 /Kids [{page}] >>"), null);
            using var target = PdfDocumentReader.Open(MiniPdf.Build($"{catalog} {(targetHasLabels ? label : string.Empty)} >>", "<< /Type /Pages /Count 1 /Kids [3 0 R] >>", page), null);
            using var budget = FuzzInputs.Budget();
            var index = atStart ? 0 : 1;
            PdfDocumentPageOperations.InsertPages(target, index, source, [0], budget.Token);
            var expected = sourceHasLabels ? "B4" : null;
            if (!sourceHasLabels && targetHasLabels)
            {
                expected = atStart ? "1" : "B5";
            }

            return PdfDocumentLabels.GetPageLabel(target, index) == expected && PdfDocumentPages.GetPage(target, index).Id.IsValid;
        });

    /// <summary>Moving a page, reversing the document, inserting copies and deleting duplicates follows the list model.</summary>
    [Test]
    public void PageOrderAgreesAfterEachEdit() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(
            static (nested, first, self) =>
            {
                using var doc = PdfDocumentReader.Open(nested ? EditingTestDocuments.CreateStructured() : EditingTestDocuments.CreateFlat(Pages), null);
                using var other = PdfDocumentReader.Open(EditingTestDocuments.CreateFlat(Pages), null);
                List<string> expected = [.. EditingTestDocuments.PageTexts(doc)];
                var from = first ? 0 : expected.Count - 1;
                var to = first ? expected.Count - 1 : 0;
                var moved = expected[from];
                expected.RemoveAt(from);
                expected.Insert(to, moved);
                PdfDocumentPageOperations.MovePages(doc, [from], to);
                if (!EditingTestDocuments.PageTexts(doc).SequenceEqual(expected))
                {
                    return false;
                }

                expected.Reverse();
                PdfDocumentPageOperations.ReorderPages(doc, Enumerable.Range(0, expected.Count).Reverse().ToArray());
                var source = self ? doc : other;
                var copied = EditingTestDocuments.PageTexts(source)[1];
                PdfDocumentPageOperations.InsertPages(doc, 1, source, [1, 1]);
                expected.Insert(1, copied);
                expected.Insert(1, copied);
                PdfDocumentPageOperations.DeletePages(doc, [from, from]);
                expected.RemoveAt(from);
                using var saved = PdfDocumentReader.Open(PdfDocumentPageOperations.ExtractPages(doc, [1, 0]), null);
                return EditingTestDocuments.PageTexts(doc).SequenceEqual(expected) && EditingTestDocuments.PageTexts(saved).SequenceEqual([expected[1], expected[0]]);
            },
            iter: Samples);

    /// <summary>Both overloads for page subsets keep the requested page and its effective rotation.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task AsyncEditsPreserveTheSelectedPage() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(
            static async (report, reverse) =>
            {
                using var doc = PdfDocumentReader.Open(EditingTestDocuments.CreateFlat(Pages), null);
                using var source = PdfDocumentReader.Open(EditingTestDocuments.CreateStructured(), null);
                using var budget = FuzzInputs.Budget();
                var token = budget.Token;
                var index = reverse ? 1 : 0;
                int[] selected = [index];
                var original = PdfDocumentPages.GetPage(source, index);
                var label = EditingTestDocuments.PageTexts(source)[index];
                const int half = Quarter + Quarter;
                var direction = reverse ? -Quarter : Quarter;
                if (report)
                {
                    await PdfDocumentPageEditing.InsertPagesAsync(doc, 0, source, selected, new(), token);
                }
                else
                {
                    await PdfDocumentPageEditing.InsertPagesAsync(doc, 0, source, selected, token);
                }

                int[] first = [0];
                await PdfDocumentPageEditing.RotatePagesAsync(doc, first, direction, token);
                await PdfDocumentPageEditing.MovePagesAsync(doc, first, 1, token);
                if (report)
                {
                    await PdfDocumentPageEditing.DeletePagesAsync(doc, first, new(), token);
                }
                else
                {
                    await PdfDocumentPageEditing.DeletePagesAsync(doc, first, token);
                }

                var file = report ? await PdfDocumentPageEditing.ExtractPagesAsync(doc, first, new(), token) : await PdfDocumentPageEditing.ExtractPagesAsync(doc, first, token);
                using var result = PdfDocumentReader.Open(file, null);
                await Assert.That(EditingTestDocuments.PageTexts(result).Single()).IsEqualTo(label);
                await Assert.That(PdfDocumentPages.GetPage(result, 0).Rotation).IsEqualTo((original.Rotation + direction + half + half) % (half + half));
            },
            iter: Samples);

    /// <summary>Invalid orders and deletions are rejected without changing either page.</summary>
    [Test]
    public void InvalidOrdersLeaveTheSequenceIntact() =>
        Gen.Bool.Sample(static first =>
        {
            using var doc = PdfDocumentReader.Open(EditingTestDocuments.CreateFlat(Pages), null);
            var before = EditingTestDocuments.PageTexts(doc);
            var bad = first ? -1 : Pages;
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentPageOperations.RotatePages(doc, [bad], Quarter));
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentPageOperations.DeletePages(doc, Enumerable.Range(0, Pages).ToArray()));
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentPageOperations.MovePages(doc, [0, 0], 0));
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentPageOperations.ReorderPages(doc, [0]));
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentPageOperations.ReorderPages(doc, new int[Pages]));
            return EditingTestDocuments.PageTexts(doc).SequenceEqual(before);
        });
}
