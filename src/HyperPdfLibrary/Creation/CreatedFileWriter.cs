// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using HyperPdfLibrary.AssociatedFiles;
using HyperPdfLibrary.Compat;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Creation;

/// <summary>Writes an embedded file and its file specification (ISO 32000-2 7.11.4) into a new document.</summary>
internal static class CreatedFileWriter
{
    /// <summary>Writes a file.</summary>
    /// <param name="builder">The document.</param>
    /// <param name="spec">The file.</param>
    /// <returns>The file specification's object.</returns>
    /// <exception cref="ArgumentException">The name is empty or the MIME type is not valid.</exception>
    internal static PdfObjectId Write(PdfDocumentBuilder builder, PdfAttachmentSpec spec)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(spec.Name);
        var names = builder.Names;
        var data = spec.Data.Span;
        var stream = new PdfDictionary(null);
        stream.Set(KnownName.Type, PdfValue.FromName(KnownName.EmbeddedFile));

        // PDF/A-3 and PDF/A-4f ask every associated file for a MIME type and a relationship.
        var mime = spec.MimeType ?? PdfEmbeddedFileWriter.UnknownMimeType;
        ValidateMime(mime);
        stream.Set(KnownName.Subtype, PdfValue.FromName(names.Intern(Encoding.ASCII.GetBytes(mime))));
        var parameters = new PdfDictionary(null);
        parameters.Set(KnownName.Size, PdfValue.FromInteger(data.Length));
        PdfEmbeddedFileWriter.SetDate(parameters, KnownName.CreationDate, spec.Created);
        PdfEmbeddedFileWriter.SetDate(parameters, KnownName.ModDate, spec.Modified);
        Span<byte> hash = stackalloc byte[Md5.HashLength];
        _ = Md5.HashData(data, hash);
        parameters.Set(KnownName.CheckSum, PdfValue.FromString(hash.ToArray()));
        stream.Set(KnownName.Params, PdfValue.FromDictionary(parameters));
        byte[] bytes;
        if (spec.Compress && !data.IsEmpty)
        {
            stream.Set(KnownName.Filter, PdfValue.FromName(KnownName.FlateDecode));
            bytes = Compress(data);
        }
        else
        {
            bytes = data.ToArray();
        }

        var streamId = builder.Add(PdfValue.FromStream(new(stream, bytes)));
        var files = new PdfDictionary(null);
        files.Set(KnownName.F, PdfValue.FromReference(streamId));
        files.Set(KnownName.UF, PdfValue.FromReference(streamId));
        var filespec = new PdfDictionary(null);
        filespec.Set(KnownName.Type, PdfValue.FromName(KnownName.Filespec));
        filespec.Set(KnownName.F, PdfValue.FromString(Encoding.ASCII.GetBytes(PdfEmbeddedFileWriter.AsciiName(spec.Name))));
        filespec.Set(KnownName.UF, PdfValue.FromString(PdfText.Encode(spec.Name)));
        filespec.Set(KnownName.EF, PdfValue.FromDictionary(files));
        if (!string.IsNullOrEmpty(spec.Description))
        {
            filespec.Set(KnownName.Desc, PdfValue.FromString(PdfText.Encode(spec.Description)));
        }

        var relationship = spec.Relationship ?? PdfFileRelationship.Unspecified;
        filespec.Set(names.Intern("AFRelationship"u8), PdfValue.FromName(names.Intern(relationship.ToString())));
        return builder.Add(PdfValue.FromDictionary(filespec));
    }

    /// <summary>Makes an <c>/AF</c> array of file specifications.</summary>
    /// <param name="files">The file specifications.</param>
    /// <returns>The array.</returns>
    internal static PdfArray ToArray(List<PdfObjectId> files)
    {
        var array = new PdfArray(null, files.Count);
        foreach (var file in files)
        {
            array.Add(PdfValue.FromReference(file));
        }

        return array;
    }

    /// <summary>Checks that a string is a MIME type: a type and a subtype separated by a slash.</summary>
    /// <param name="mime">The type.</param>
    /// <exception cref="ArgumentException">The type is not valid.</exception>
    private static void ValidateMime(string mime)
    {
        var slash = mime.IndexOf('/', StringComparison.Ordinal);
        var valid = slash > 0 && slash < mime.Length - 1 && mime.IndexOf('/', slash + 1) < 0;
        foreach (var character in mime)
        {
            valid &= character == '/' || char.IsAsciiLetterOrDigit(character) || "!#$&-^_.+".Contains(character, StringComparison.Ordinal);
        }

        if (!valid)
        {
            throw new ArgumentException($"'{mime}' is not a MIME type such as text/csv.", nameof(mime));
        }
    }

    /// <summary>Compresses bytes with Flate.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The zlib stream.</returns>
    private static byte[] Compress(ReadOnlySpan<byte> data)
    {
        var output = default(PooledBuffer);
        try
        {
            ZLibCodec.Compress(data, ref output);
            return output.WrittenSpan.ToArray();
        }
        finally
        {
            output.Dispose();
        }
    }
}
