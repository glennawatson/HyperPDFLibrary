// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks embedded annotation data, geometry, display names and removal independently of the document name tree.</summary>
public sealed class PdfDocumentFileAttachmentAnnotationsFuzzTests
{
    /// <summary>The archival part permitting arbitrary embedded files.</summary>
    private const int PartThree = 3;

    /// <summary>The number of generated attachment edits.</summary>
    private const int Samples = 24;

    /// <summary>A direct page needs an indirect annotation array for publication and never writes a reference to object zero as its page.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task DirectPagesRequireAnEditableArray() =>
        Gen.Bool.SampleAsync(static async editable =>
        {
            using var doc = PdfDocumentReader.Open(
                MiniPdf.Build(
                    "<< /Type /Catalog /Pages 2 0 R >>",
                    $"<< /Type /Pages /Count 1 /Kids [<< /Type /Page /MediaBox [0 0 20 20] /Annots {(editable ? "3 0 R" : "[]")} >>] >>",
                    "[]"),
                null);
            var spec = new PdfAttachmentSpec("note", "text"u8.ToArray());
            var box = new PdfRectangle(0, 0, 1, 1);
            await Assert.That(() => PdfDocumentFileAttachmentAnnotations.AddFileAttachmentAnnotation(doc, 0, box, spec, (PdfAttachmentIcon)(-1), null)).Throws<ArgumentOutOfRangeException>();
            if (editable)
            {
                var id = PdfDocumentFileAttachmentAnnotations.AddFileAttachmentAnnotation(doc, 0, box, spec, PdfAttachmentIcon.Tag, null);
                await Assert.That(StoreReading.GetDictionary(doc.Objects, id)!.ContainsKey(KnownName.P)).IsFalse();
                await Assert.That(PdfDocumentFileAttachmentAnnotations.RemoveFileAttachmentAnnotation(doc, 0, id with { Generation = id.Generation + 1 })).IsFalse();
                await Assert.That(PdfDocumentFileAttachmentAnnotations.RemoveFileAttachmentAnnotation(doc, 0, id)).IsTrue();
            }
            else
            {
                await Assert.That(() => PdfDocumentFileAttachmentAnnotations.AddFileAttachmentAnnotation(doc, 0, box, spec, PdfAttachmentIcon.Tag, null)).Throws<InvalidOperationException>();
            }

            await Assert.That(PdfDocumentFileAttachmentAnnotations.GetFileAttachmentAnnotations(doc)).IsEmpty();
        });

    /// <summary>Each icon has an appearance and preserves its file and rectangle across a save.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task IconsKeepTheirContentsAndBounds() =>
        FuzzShapes.Cycle(static shape => Gen.Select(FuzzInputs.Bytes, Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).SampleAsync(
            static async (bytes, archive, caption, start) =>
            {
                using var document = archive ? PdfDocumentReader.Open(PdfAFixtures.Create(new(PartThree, "B")), null) : FormDesignDocuments.OpenPlain(1);
                var rectangle = new PdfRectangle(start, start, start + 1, start + 1);
                var spec = new PdfAttachmentSpec("章.txt", bytes);
                using var budget = FuzzInputs.Budget();
                foreach (var icon in Enum.GetValues<PdfAttachmentIcon>())
                {
                    var id = PdfDocumentFileAttachmentAnnotations.AddFileAttachmentAnnotation(document, 0, rectangle, spec, icon, caption ? "See note" : null);
                    await Assert.That(PdfDocumentFileAttachmentAnnotations.GetFileAttachmentAnnotations(document).Single().Id).IsEqualTo(id);
                    using var reopened = PdfDocumentReader.Open(FormDesignDocuments.SaveCompact(document), null);
                    var annotation = PdfDocumentFileAttachmentAnnotations.GetFileAttachmentAnnotations(reopened, 0).Single();
                    await Assert.That(annotation.PageIndex).IsEqualTo(0);
                    await Assert.That(annotation.FileSpecification.IsValid).IsTrue();
                    await Assert.That(annotation.Icon).IsEqualTo(icon.ToString());
                    await Assert.That(annotation.Bounds).IsEqualTo(rectangle);
                    await Assert.That(annotation.Contents).IsEqualTo(caption ? "See note" : spec.Name);
                    await Assert.That(annotation.FileName).IsEqualTo(spec.Name);
                    await Assert.That(annotation.Data!.DecodeToArray(budget.Token).AsSpan().SequenceEqual(bytes)).IsTrue();
                    await Assert.That(PdfDocumentAttachments.GetAttachments(reopened)).IsEmpty();
                    await Assert.That(PdfDocumentFileAttachmentAnnotations.RemoveFileAttachmentAnnotation(document, 0, id)).IsTrue();
                    await Assert.That(PdfDocumentFileAttachmentAnnotations.RemoveFileAttachmentAnnotation(document, 0, id)).IsFalse();
                    await Assert.That(PdfDocumentFileAttachmentAnnotations.GetFileAttachmentAnnotations(document)).IsEmpty();
                }
            },
            iter: Samples);

    /// <summary>Only file attachment annotations are listed. Missing specifications and optional keys use their defaults.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task IncompleteAnnotationsUseTheAvailableFileStream() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(static async (hasFiles, unicode, hasData) =>
        {
            var files = hasFiles ? $" /FS << /F (name) /EF << /{(unicode ? "UF" : "F")} {(hasData ? "5 0 R" : "null")} >> >>" : string.Empty;
            using var document = PdfDocumentReader.Open(
                MiniPdf.Build(
                    "<< /Type /Catalog /Pages 2 0 R >>",
                    "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [null << /Subtype /Link >> 4 0 R] >>",
                    $"<< /Subtype /FileAttachment{files} >>",
                    "<< /Length 1 >>\nstream\nA\nendstream"),
                null);
            var annotation = PdfDocumentFileAttachmentAnnotations.GetFileAttachmentAnnotations(document).Single();
            await Assert.That(annotation.Data is not null).IsEqualTo(hasData && hasFiles);
            await Assert.That(annotation.Contents).IsNull();
            await Assert.That(annotation.FileName).IsEqualTo(hasFiles ? "name" : null);
            await Assert.That(annotation.Icon).IsEqualTo(nameof(PdfAttachmentIcon.PushPin));
            await Assert.That(annotation.Bounds).IsEqualTo(default(PdfRectangle));
            await Assert.That(PdfDocumentFileAttachmentAnnotations.RemoveFileAttachmentAnnotation(document, 0, annotation.Id)).IsTrue();
            await Assert.That(PdfDocumentFileAttachmentAnnotations.GetFileAttachmentAnnotations(document)).IsEmpty();
        });
}
