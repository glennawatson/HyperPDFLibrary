// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.AssociatedFiles;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks attachment bytes, original name encodings and the state before and after edits.</summary>
public sealed class PdfDocumentAttachmentEditingFuzzTests
{
    /// <summary>The PDF/A part supporting arbitrary associated files.</summary>
    private const int PartThree = 3;

    /// <summary>The number of generated documents per property.</summary>
    private const int Samples = 24;

    /// <summary>The MIME type used when a new type was explicitly supplied.</summary>
    private const string Mime = "text/plain";

    /// <summary>Changing dates does not replace content with empty bytes or discard other parameters and associations.</summary>
    [Test]
    public void DateChangesRetainBytesAndOtherAssociations() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).Sample(
            static (bytes, archive) =>
            {
                using var doc = archive ? PdfDocumentReader.Open(PdfAFixtures.Create(new(PartThree, "B")), null) : FormDesignDocuments.OpenPlain(1);
                using var budget = FuzzInputs.Budget();
                var spec = new PdfAttachmentSpec("first", bytes) { MimeType = Mime, Modified = DateTimeOffset.UnixEpoch };
                var first = PdfDocumentAttachmentEditing.AddAttachment(doc, spec);
                var second = PdfDocumentAttachmentEditing.AddAttachment(doc, spec with { Name = "other" });
                var changed = DateTimeOffset.UnixEpoch.AddDays(bytes.Length);
                if (!PdfDocumentAttachmentEditing.UpdateAttachment(doc, spec.Name, new() { Created = changed }))
                {
                    return false;
                }

                var updated = PdfDocumentAttachments.GetAttachments(doc)[0];
                if (updated.Created != changed || updated.Modified != spec.Modified || updated.MimeType != Mime || !updated.Data!.DecodeToArray(budget.Token).AsSpan().SequenceEqual(bytes))
                {
                    return false;
                }

                var af = doc.Objects.Names.Intern("AF"u8);
                if (!archive)
                {
                    doc.Catalog.Set(af, PdfValue.FromArray(new(doc.Objects, [PdfValue.FromReference(second)])));
                }

                return PdfDocumentAttachmentEditing.RemoveAttachment(doc, spec.Name) && doc.Catalog.GetArray(af) is { Count: 1 } kept && kept.GetRaw(0).AsReference() == second
                    && StoreReading.GetObject(doc.Objects, first).IsNull;
            },
            iter: Samples);

    /// <summary>Embedded files round trip through both edit interfaces and retain the same identity after renaming.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task EmbeddedBytesAndParametersSurviveRename() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            FuzzInputs.Bytes,
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).SampleAsync(
            static async (data, archive, compress, asynchronous) =>
            {
                using var doc = archive ? PdfDocumentReader.Open(PdfAFixtures.Create(new(PartThree, "B")), null) : FormDesignDocuments.OpenPlain(1);
                using var budget = FuzzInputs.Budget();
                var token = budget.Token;
                var date = DateTimeOffset.UnixEpoch.AddSeconds(data.Length);
                var name = string.Create(CultureInfo.InvariantCulture, $"preuve-{data.Length}.txt");
                var spec = new PdfAttachmentSpec(name, data) { Created = date, Compress = compress, Description = name, MimeType = archive ? string.Empty : Mime };
                var id = asynchronous ? await PdfDocumentAttachmentEditing.AddAttachmentAsync(doc, spec, token) : PdfDocumentAttachmentEditing.AddAttachment(doc, spec);
                var added = PdfDocumentAttachments.GetAttachments(doc).Single();
                await Assert.That(added.Id).IsEqualTo(id);
                await Assert.That(added.Key).IsEqualTo(name);
                await Assert.That(added.Created).IsEqualTo(date);
                await Assert.That(added.Size).IsEqualTo(data.Length);
                await Assert.That(added.Description).IsEqualTo(name);
                await Assert.That(added.MimeType).IsEqualTo(archive ? PdfEmbeddedFileWriter.UnknownMimeType : Mime);
                await Assert.That(added.Data!.DecodeToArray(token).AsSpan().SequenceEqual(data)).IsTrue();
                var change = new PdfAttachmentChange
                {
                    Name = "章.txt",
                    Data = data.Reverse().ToArray(),
                    MimeType = string.Empty,
                    Modified = date,
                    Relationship = PdfFileRelationship.Data,
                    Description = string.Empty,
                };
                var done = asynchronous ? await PdfDocumentAttachmentEditing.UpdateAttachmentAsync(doc, name, change, token) : PdfDocumentAttachmentEditing.UpdateAttachment(doc, name, change);
                await Assert.That(done).IsTrue();
                using var saved = PdfDocumentReader.Open(FormDesignDocuments.SaveCompact(doc), null);
                var updated = PdfDocumentAttachments.GetAttachments(saved).Single();
                await Assert.That(updated.Name).IsEqualTo(change.Name);
                await Assert.That(updated.Description).IsNull();
                await Assert.That(updated.MimeType).IsEqualTo(archive ? PdfEmbeddedFileWriter.UnknownMimeType : null);
                await Assert.That(updated.Modified).IsEqualTo(date);
                await Assert.That(updated.Relationship).IsEqualTo(change.Relationship);
                await Assert.That(updated.Data!.DecodeToArray(token).SequenceEqual(data.Reverse())).IsTrue();
                await Assert.That(PdfDocumentAttachments.GetAttachments(doc).Single().Id).IsEqualTo(id);
                var removed = asynchronous ? await PdfDocumentAttachmentEditing.RemoveAttachmentAsync(doc, change.Name!, token) : PdfDocumentAttachmentEditing.RemoveAttachment(doc, change.Name!);
                await Assert.That(removed).IsTrue();
                await Assert.That(PdfDocumentAttachments.GetAttachments(doc)).IsEmpty();
                await Assert.That(PdfDocumentAttachmentEditing.RemoveAttachment(doc, name)).IsFalse();
                await Assert.That(PdfDocumentAttachmentEditing.UpdateAttachment(doc, name, change)).IsFalse();
            },
            iter: Samples);

    /// <summary>A UTF-16 name-tree key for an ASCII name remains addressable, including for inline file specifications.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task ExistingKeysAreRemovedUsingTheirOriginalBytes() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(static async (indirect, rename) =>
        {
            const string inlineSpec = "<< /Type /Filespec /F (a) /AFRelationship /1 >>";
            using var doc = PdfDocumentReader.Open(
                MiniPdf.Build(
                    $"<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [<FEFF0061> {(indirect ? "4 0 R" : inlineSpec)}] >> >> >>",
                    "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
                    inlineSpec),
                null);
            var attached = PdfDocumentAttachments.GetAttachments(doc).Single();
            await Assert.That(attached.Key).IsEqualTo("a");
            await Assert.That(attached.Relationship).IsNull();
            var change = new PdfAttachmentChange { Name = "b", Created = DateTimeOffset.UnixEpoch };
            if (!indirect)
            {
                await Assert.That(() => PdfDocumentAttachmentEditing.UpdateAttachment(doc, attached.Key, change)).Throws<InvalidOperationException>();
            }

            if (indirect && rename)
            {
                await Assert.That(PdfDocumentAttachmentEditing.UpdateAttachment(doc, attached.Key, change)).IsTrue();
                await Assert.That(PdfDocumentAttachments.GetAttachments(doc).Single().Key).IsEqualTo(change.Name);
            }

            var key = indirect && rename ? change.Name! : attached.Key;
            await Assert.That(PdfDocumentAttachmentEditing.RemoveAttachment(doc, key)).IsTrue();
            await Assert.That(PdfDocumentAttachments.GetAttachments(doc)).IsEmpty();
        });

    /// <summary>Cancellation does not add, rename or remove even when there is no name tree to prefetch.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task CancelledEditsDoNotChangeTheNameTree() =>
        Gen.Bool.SampleAsync(static async existing =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var spec = new PdfAttachmentSpec("a", ReadOnlyMemory<byte>.Empty);
            if (existing)
            {
                _ = PdfDocumentAttachmentEditing.AddAttachment(doc, spec);
            }

            var token = new CancellationToken(true);
            await Assert.That(() => PdfDocumentAttachmentEditing.AddAttachmentAsync(doc, spec, token).AsTask()).Throws<OperationCanceledException>();
            await Assert.That(() => PdfDocumentAttachmentEditing.RemoveAttachmentAsync(doc, spec.Name, token).AsTask()).Throws<OperationCanceledException>();
            await Assert.That(() => PdfDocumentAttachmentEditing.UpdateAttachmentAsync(doc, spec.Name, new(), token).AsTask()).Throws<OperationCanceledException>();
            await Assert.That(PdfDocumentAttachments.GetAttachments(doc).Count).IsEqualTo(existing ? 1 : 0);
        });
}
