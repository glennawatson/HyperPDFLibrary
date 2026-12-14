// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Compat;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks stream diagnostic limits and the checker shared by consecutive document checks.</summary>
public sealed class PdfDocumentCheckerFuzzTests
{
    /// <summary>The first stream's indirect object number.</summary>
    private const int StreamNumber = 4;

    /// <summary>A check uses the document's configured limit with either syntax for the Flate filter.</summary>
    [Test]
    public void ChecksHonorTheConfiguredStreamLimit() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (value, bounded, array) =>
        {
            var data = new byte[StreamNumber + value];
            Array.Fill(data, value);
            using var output = new MemoryStream();
            using (var encoder = new ZLibStream(output, CompressionLevel.Fastest, true))
            {
                encoder.Write(data);
            }

            var filter = array ? "/Filter [/Fl]" : "/Filter /FlateDecode";
            var bytes = StructureDocuments.Build(string.Empty, string.Empty, MiniPdf.Stream(filter, Encoding.Latin1.GetString(output.ToArray())));
            using var doc = PdfDocumentReader.OpenWith(bytes, new() { MaxDecompressedBytes = bounded ? data.Length - 1 : data.Length });
            var report = PdfDocumentCheck.Check(doc, PdfCheckOptions.Default);
            return report.StreamsChecked == 1 && report.Faults.Any(static fault => fault.ObjectNumber == StreamNumber && fault.Code == PdfDiagnosticCode.TruncatedStream) == bounded;
        });

    /// <summary>The fixed library limit records a truncation; a smaller caller limit needs a full decoding check.</summary>
    [Test]
    public void StreamingResultsDistinguishConfiguredAndGeneralLimits() =>
        Gen.Select(Gen.OneOf(ZLibCheck.Clean, ZLibCheck.Unsound, ZLibCheck.TooLong), Gen.Bool, Gen.Byte).Sample(static (result, general, number) =>
        {
            var context = PdfOpenContext.Create(new() { MaxDecompressedBytes = general ? PdfLimits.MaxDecodedLength : 1 });
            var accepted = PdfDocumentChecker.AcceptFlateCheck(result, context, number);
            var truncated = result == ZLibCheck.TooLong && general;
            var faults = context.Snapshot();
            return accepted == (result == ZLibCheck.Clean || truncated)
                && faults.Length == (truncated ? 1 : 0) && Array.TrueForAll(faults, fault => fault.Code == PdfDiagnosticCode.DecodeSizeCapped && fault.ObjectNumber == number);
        });
}
