// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks file edits against shared streams, duplicate names and references elsewhere in the document.</summary>
public sealed class PdfAttachmentEditingFuzzTests
{
    /// <summary>The number of generated document variants.</summary>
    private const int Samples = 32;

    /// <summary>Changing or removing one file cannot change another file that points at the same stream.</summary>
    [Test]
    public void FileSpecificationsDoNotOwnSharedStreams() =>
        FuzzShapes.Cycle(static shape => Gen.Select(FuzzInputs.Bytes, Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(
            static (newBytes, update, unicode) =>
            {
                var platform = unicode ? "/UF 5 0 R /F 6 0 R" : "/F 5 0 R";
                using var doc = PdfDocumentReader.Open(
                    MiniPdf.Build(
                        "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) 3 0 R (b) 4 0 R] >> >> /AF [3 0 R 4 0 R null] >>",
                        "<< /Type /Pages /Count 0 /Kids [] >>",
                        $"<< /F (alpha) /EF << {platform} >> >>",
                        "<< /F (beta) /EF << /F 5 0 R >> >>",
                        "<< /Length 1 >>\nstream\nB\nendstream",
                        "<< /Length 1 >>\nstream\nA\nendstream"),
                    null);
                using var budget = FuzzInputs.Budget();
                if (update && !PdfDocumentAttachmentEditing.UpdateAttachment(doc, "a", new() { Data = newBytes }))
                {
                    return false;
                }

                if (!PdfDocumentAttachmentEditing.RemoveAttachment(doc, "a"))
                {
                    return false;
                }

                var other = PdfDocumentAttachments.GetAttachments(doc).Single();
                using var saved = PdfDocumentReader.Open(FormDesignDocuments.SaveCompact(doc), null);
                return other.Key == "b" && other.Data!.DecodeToArray(budget.Token).AsSpan().SequenceEqual("B"u8)
                    && PdfDocumentAttachments.GetAttachments(saved).Single().Data!.DecodeToArray(budget.Token).AsSpan().SequenceEqual("B"u8)
                    && PdfDocumentEditing.Undo(doc) && PdfDocumentAttachments.GetAttachments(doc)[0].Data!.DecodeToArray(budget.Token).AsSpan().SequenceEqual(update ? newBytes : "B"u8);
            },
            iter: Samples);

    /// <summary>A change may give the attachment its current name, a new name or no name; only a new name moves it.</summary>
    [Test]
    public void OnlyANewNameMovesTheAttachment() =>
        Gen.Select(FuzzInputs.Bytes, Gen.OneOf(Gen.Const(static () => (string?)null), Gen.Const("a"), Gen.Const("c"))).Sample(
            static (bytes, name) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                _ = PdfDocumentAttachmentEditing.AddAttachment(doc, new("a", bytes));
                var updated = PdfDocumentAttachmentEditing.UpdateAttachment(doc, "a", new() { Name = name, Description = "d" });
                var attachment = PdfDocumentAttachments.GetAttachments(doc).Single();
                return updated && attachment.Key == (name ?? "a") && attachment.Description == "d";
            },
            iter: Samples);

    /// <summary>Invalid renames leave bytes, file properties and name tree unchanged in an already open transaction.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task InvalidNamesCannotChangeTheStream() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).SampleAsync(
            static async (bytes, blank) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                using var budget = FuzzInputs.Budget();
                var spec = new PdfAttachmentSpec("a", bytes);
                _ = PdfDocumentAttachmentEditing.AddAttachment(doc, spec);
                _ = PdfDocumentAttachmentEditing.AddAttachment(doc, spec with { Name = "b" });
                using var transaction = PdfDocumentEditing.BeginEdit(doc, "Set attachment properties");
                var change = new PdfAttachmentChange { Data = "new"u8.ToArray(), Description = "not applied", Name = blank ? " " : "b" };
                await Assert.That(() => PdfDocumentAttachmentEditing.UpdateAttachment(doc, "a", change)).Throws<ArgumentException>();
                await Assert.That(() => PdfDocumentAttachmentEditing.AddAttachment(doc, spec)).Throws<ArgumentException>();
                transaction.Commit();
                var original = PdfDocumentAttachments.GetAttachments(doc)[0];
                await Assert.That(original.Description).IsNull();
                await Assert.That(original.Data!.DecodeToArray(budget.Token).AsSpan().SequenceEqual(bytes)).IsTrue();
            },
            iter: Samples);
}
