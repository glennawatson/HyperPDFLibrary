// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Editing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks page transform validation, clipping and the movement of annotation geometry.</summary>
public sealed class PdfDocumentContentTransformsFuzzTests
{
    /// <summary>Moves content once per page and preserves stream order, annotation identity and the original page box.</summary>
    /// <returns>The generated transformations.</returns>
    [Test]
    public Task TranslationKeepsTheOriginalContent() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).SampleAsync(static async (offset, move, clip, asynchronous) =>
        {
            using var budget = FuzzInputs.Budget();
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                "/Contents 4 0 R /Annots [5 0 R 5 0 R null << /Subtype /Text >>]",
                MiniPdf.Stream(string.Empty, "q Q"),
                "<< /Type /Annot /Subtype /Ink /Rect [0 0 1 1] /L [0 0 1] /InkList [[0 0 1 1] null] /AP << /N << /On 6 0 R /Off 7 0 R /Other 0 >> /R 6 0 R /D 0 >> >>",
                MiniPdf.Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Matrix [1 0 0 1 1 0]", string.Empty),
                MiniPdf.Stream(string.Empty, string.Empty));
            int[] pages = [0, 0];
            var box = PdfDocumentPages.GetPage(doc, 0).CropBox;
            var options = PdfContentTransformOptions.Default with { Clip = clip ? box : null, TransformAnnotations = move };
            var transform = Matrix3x2.CreateTranslation(offset, -offset);
            if (asynchronous)
            {
                await PdfDocumentContentTransforms.TransformPagesAsync(doc, pages, transform, options, budget.Token);
            }
            else
            {
                PdfDocumentContentTransforms.TransformPages(doc, pages, transform, options);
            }

            var page = PdfDocumentPages.GetPage(doc, 0);
            var notes = page.Dictionary.GetArray(KnownName.Annots)!;
            await Assert.That(notes.GetRaw(0)).IsEqualTo(notes.GetRaw(1));
            var note = notes.GetDictionary(0)!;
            var shift = move ? offset : 0;
            await Assert.That(note.TryGetRectangle(KnownName.Rect, out var area)).IsTrue();
            await Assert.That(area).IsEqualTo(new(shift, -shift, shift + 1, 1 - shift));
            await Assert.That(note.GetArray(KnownName.L)!.GetInt32(0)).IsEqualTo(shift);
            var streams = OverlayTests.Streams(doc, 0);
            await Assert.That(streams[1]).IsEqualTo("q Q");
            await Assert.That(streams[0].Contains("W", StringComparison.Ordinal)).IsEqualTo(clip);
            await Assert.That(streams[^1]).IsEqualTo("Q\n");
            await Assert.That(page.CropBox).IsEqualTo(box);
        });

    /// <summary>Non-finite entries and singular linear parts are refused before the editor changes the page.</summary>
    [Test]
    public void InvalidTransformsAreAtomic() =>
        Gen.OneOf(float.NaN, float.NegativeInfinity, float.PositiveInfinity).Sample(static value =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            Matrix3x2[] invalid =
            [
                new(value, 0, 0, 1, 0, 0), new(1, value, 0, 1, 0, 0), new(1, 0, value, 1, 0, 0),
                new(1, 0, 0, value, 0, 0), new(1, 0, 0, 1, value, 0), new(1, 0, 0, 1, 0, value),
                new(float.MaxValue, float.MaxValue, float.MaxValue, float.MaxValue, 0, 0), default,
            ];
            foreach (var matrix in invalid)
            {
                _ = Assert.Throws<ArgumentException>(() => PdfDocumentContentTransforms.TransformPages(doc, [0], matrix, PdfContentTransformOptions.Default));
            }

            _ = Assert.Throws<ArgumentException>(() => PdfDocumentContentTransforms.TransformPages(doc, [0], Matrix3x2.Identity, new() { Clip = default(PdfRectangle) }));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentContentTransforms.TransformPages(doc, [-1], Matrix3x2.Identity, PdfContentTransformOptions.Default));
            return !StoreEditing.HasEdits(doc.Objects);
        });
}
