// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that inferred tags are recorded in the XMP, or the reader is warned that they could not be.</summary>
public sealed class InferredTagsXmpFuzzTests
{
    /// <summary>The number of generated documents.</summary>
    private const int Samples = 300;

    /// <summary>The highest PDF/A part, and the value that claims none.</summary>
    private const int Parts = 4;

    /// <summary>The kinds of metadata.</summary>
    private enum Packet
    {
        /// <summary>No metadata stream.</summary>
        Missing = 0,

        /// <summary>A UTF-8 packet.</summary>
        Utf8 = 1,

        /// <summary>A UTF-16 packet, which cannot take an extension schema.</summary>
        Utf16 = 2,

        /// <summary>A packet that says the tags were inferred already.</summary>
        Marked = 3,

        /// <summary>A packet that is not well formed.</summary>
        Damaged = 4,

        /// <summary>A packet held in the catalog by value, which only an edit in memory can do.</summary>
        Direct = 5,
    }

    /// <summary>The XMP says the tags were inferred, or a warning says it does not.</summary>
    [Test]
    public void TagsAreRecordedOrWarnedAbout() =>
        Gen.Select(Gen.Enum<Packet>(), Gen.Int[0, Parts]).Sample(Records, iter: Samples);

    /// <summary>Marks one document.</summary>
    /// <param name="packet">The metadata it has.</param>
    /// <param name="part">The PDF/A part it claims, or zero.</param>
    /// <returns><see langword="true"/> when the mark is recorded or warned about.</returns>
    private static bool Records(Packet packet, int part)
    {
        using var document = PdfDocumentReader.Open(Build(packet, part), null);
        if (packet == Packet.Direct)
        {
            var direct = new PdfStream(new(document.Objects), Encoding.UTF8.GetBytes(Metadata(part, string.Empty)));
            document.Catalog.Set(KnownName.Metadata, PdfValue.FromStream(direct));
        }

        var report = new OptimizeReportBuilder();
        InferredTagsXmp.Mark(document, report);
        if (report.Build(0, 0, PdfOptimizeMode.Rewritten).Warnings.Count > 0)
        {
            return true;
        }

        var root = StoreReading.Resolve(document.Objects, document.Objects.Trailer.GetRaw(KnownName.Root)).AsDictionary()!;
        var written = StoreReading.Resolve(document.Objects, root.GetRaw(KnownName.Metadata)).AsStream()!.DecodeToArray();
        var encoding = written[0] == byte.MaxValue - 1 ? Encoding.BigEndianUnicode : Encoding.UTF8;
        return encoding.GetString(written).Contains(InferredTagsXmp.Property, StringComparison.Ordinal);
    }

    /// <summary>Builds a document.</summary>
    /// <param name="packet">The metadata it has.</param>
    /// <param name="part">The PDF/A part it claims, or zero.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(Packet packet, int part)
    {
        var mark = string.Create(
            CultureInfo.InvariantCulture,
            $"<{InferredTagsXmp.Prefix}:{InferredTagsXmp.Property} xmlns:{InferredTagsXmp.Prefix}=\"{InferredTagsXmp.Namespace}\">True</{InferredTagsXmp.Prefix}:{InferredTagsXmp.Property}>");
        var text = Metadata(part, packet == Packet.Marked ? mark : string.Empty);
        var data = packet switch
        {
            Packet.Utf16 => Encoding.Latin1.GetString([.. Encoding.BigEndianUnicode.GetPreamble(), .. Encoding.BigEndianUnicode.GetBytes(text)]),
            Packet.Damaged => text[..^Parts],
            _ => Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(text)),
        };
        var catalog = packet == Packet.Missing
            ? "<< /Type /Catalog /Pages 2 0 R >>"
            : "<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>";
        return MiniPdf.Build(
            catalog,
            "<< /Type /Pages /Count 1 /Kids [3 0 R] /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            MiniPdf.Stream("/Type /Metadata /Subtype /XML", data));
    }

    /// <summary>Writes an XMP packet.</summary>
    /// <param name="part">The PDF/A part it claims, or zero.</param>
    /// <param name="extra">Further properties.</param>
    /// <returns>The packet.</returns>
    private static string Metadata(int part, string extra)
    {
        var claim = part == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"<pdfaid:part>{part}</pdfaid:part>");
        return "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"
            + $"<rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\">{claim}{extra}</rdf:Description></rdf:RDF></x:xmpmeta>";
    }
}
