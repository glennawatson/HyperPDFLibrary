// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.AssociatedFiles;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks embedded file metadata before it is committed to the document.</summary>
public sealed class PdfEmbeddedFileWriterFuzzTests
{
    /// <summary>The generated attachment count.</summary>
    private const int Samples = 24;

    /// <summary>Invalid MIME types and relationship values cannot add objects; valid defaults depend on the association requirement.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task InvalidPropertiesAreRejectedBeforeObjectsAreAdded() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).SampleAsync(
            static async (bytes, associated, supplyMime) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                using var transaction = PdfDocumentEditing.BeginEdit(doc, "Add a file");
                var store = doc.Objects;
                var edits = new PdfObjectEdits(transaction, store);
                const string mime = "text/x.test+utf8";
                var spec = new PdfAttachmentSpec("a", bytes) { MimeType = supplyMime ? mime : null };
                await Assert.That(() => PdfEmbeddedFileWriter.Create(edits, doc, spec with { Relationship = (PdfFileRelationship)(-1) }, associated)).Throws<ArgumentOutOfRangeException>();
                string[] invalid = ["/missing", "missing/", "missing", "x/y/z", "x/y z", $"x/{new string('z', byte.MaxValue)}"];
                foreach (var bad in invalid)
                {
                    await Assert.That(() => PdfEmbeddedFileWriter.Create(edits, doc, spec with { MimeType = bad }, associated)).Throws<ArgumentException>();
                }

                var id = PdfEmbeddedFileWriter.Create(edits, doc, spec, associated);
                var file = edits.Peek(id)!;
                var stream = file.GetDictionary(KnownName.EF)!.GetDictionary(KnownName.F)!;
                var fallback = associated ? PdfEmbeddedFileWriter.UnknownMimeType : string.Empty;
                await Assert.That(store.Names.GetString(stream.GetName(KnownName.Subtype))).IsEqualTo(supplyMime ? mime : fallback);
                await Assert.That(file.ContainsKey(store.Names.Intern("AFRelationship"u8))).IsEqualTo(associated);
            },
            iter: Samples);
}
