// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>Checks writing files embedded in a created document: compression, descriptions and MIME types.</summary>
public sealed class CreatedFileWriterTests
{
    /// <summary>A file kept uncompressed, or empty, has no filter, and a description is written.</summary>
    /// <param name="compress">Whether the file asks to be compressed.</param>
    /// <param name="data">The file's bytes.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(false, "a,b")]
    [Arguments(true, "")]
    public async Task FilesThatAreNotCompressedHaveNoFilter(bool compress, string data)
    {
        var builder = new PdfDocumentBuilder();
        var spec = new PdfAttachmentSpec("data.csv", System.Text.Encoding.ASCII.GetBytes(data)) { Compress = compress, Description = "The data", MimeType = "text/csv" };

        var filespec = Written(builder, CreatedFileWriter.Write(builder, spec));
        var stream = filespec.GetDictionary(KnownName.EF)!.GetStream(KnownName.F)!;

        await Assert.That(filespec.ContainsKey(KnownName.Desc)).IsTrue();
        await Assert.That(stream.Dictionary.ContainsKey(KnownName.Filter)).IsFalse();
    }

    /// <summary>A MIME type without one type and one subtype of allowed characters is refused.</summary>
    /// <param name="mime">The MIME type.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("csv")]
    [Arguments("/csv")]
    [Arguments("text/")]
    [Arguments("text/csv/x")]
    [Arguments("text/c v")]
    public async Task OtherMimeTypesAreRefused(string mime)
    {
        var spec = new PdfAttachmentSpec("data.csv", "a"u8.ToArray()) { MimeType = mime };

        await Assert.That(() => CreatedFileWriter.Write(new(), spec)).Throws<ArgumentException>();
    }

    /// <summary>Reads back a file specification written to a builder.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="id">The file specification's object.</param>
    /// <returns>The file specification, read from the saved document.</returns>
    private static PdfDictionary Written(PdfDocumentBuilder builder, PdfObjectId id)
    {
        builder.CatalogEntries.Set(KnownName.AF, PdfValue.FromArray(CreatedFileWriter.ToArray([id])));
        _ = builder.AddSheet(1F, 1F, []);
        var document = PdfDocumentReader.Open(builder.ToArray(), null);
        return document.Objects.Catalog!.GetArray(KnownName.AF)!.GetDictionary(0)!;
    }
}
