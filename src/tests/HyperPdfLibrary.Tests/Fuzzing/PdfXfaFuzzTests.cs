// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks packet identity and raw payloads through both XFA storage forms.</summary>
public sealed class PdfXfaFuzzTests
{
    /// <summary>The number of document samples per property.</summary>
    private const int Samples = 100;

    /// <summary>Named packet lookup uses the first exact match and skips incomplete or invalid pairs.</summary>
    [Test]
    public void FindsFirstExactPacket() =>
        Gen.Select(FuzzInputs.Bytes, FuzzInputs.Bytes).Sample(
            static (first, second) =>
            {
                using var document = StructureDocuments.Open(
                    "/AcroForm << /XFA [ /invalid 4 0 R (missing) null (Data) 4 0 R (data) 5 0 R (Data) 5 0 R (tail) ] >>",
                    MiniPdf.Stream(string.Empty, Encoding.Latin1.GetString(first)),
                    MiniPdf.Stream(string.Empty, Encoding.Latin1.GetString(second)));
                var form = PdfDocumentXfa.GetXfa(document)!;
                var names = form.Packets.Select(static packet => packet.Name);
                return PdfDocumentXfa.HasXfa(document) && !form.IsSingleStream
                    && names.SequenceEqual(["Data", "data", "Data"])
                    && form.Find("Data")!.Data.AsSpan().SequenceEqual(first)
                    && form.Find("data")!.Data.AsSpan().SequenceEqual(second)
                    && form.Find("DATA") is null;
            },
            iter: Samples);

    /// <summary>A single XDP stream preserves its bytes without XML interpretation.</summary>
    [Test]
    public void SingleStreamBecomesXdpPacket() =>
        FuzzInputs.Bytes.Sample(
            static bytes =>
            {
                using var document = StructureDocuments.Open(
                    "/AcroForm << /XFA 4 0 R >>",
                    MiniPdf.Stream(string.Empty, Encoding.Latin1.GetString(bytes)));
                var form = PdfDocumentXfa.GetXfa(document)!;
                return form.IsSingleStream && form.Packets.Count == 1 && form.Find("xdp")!.Data.AsSpan().SequenceEqual(bytes);
            },
            iter: Samples);

    /// <summary>Presence distinguishes an absent entry from a present but unreadable value.</summary>
    [Test]
    public void AbsentOrNonPacketValuesProduceNoForm() =>
        Gen.OneOf(string.Empty, "/AcroForm << >>", "/AcroForm << /XFA null >>", "/AcroForm << /XFA false >>").Sample(
            static catalog =>
            {
                using var document = StructureDocuments.Open(catalog);
                return PdfDocumentXfa.HasXfa(document) == catalog.Contains("false", StringComparison.Ordinal)
                    && PdfDocumentXfa.GetXfa(document) is null;
            },
            iter: Samples);
}
