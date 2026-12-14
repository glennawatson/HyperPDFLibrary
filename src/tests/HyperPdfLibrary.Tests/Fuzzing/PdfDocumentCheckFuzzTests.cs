// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that diagnostics and object counts agree across the byte, file and open-document APIs.</summary>
public sealed class PdfDocumentCheckFuzzTests
{
    /// <summary>The number of independent on-disk comparisons.</summary>
    private const int Samples = 16;

    /// <summary>A strict open reports an unreadable file; a successful open yields the same faults on each check.</summary>
    /// <returns>The file comparisons.</returns>
    [Test]
    public Task ChecksAreRepeatableAcrossOpenModes() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).SampleAsync(
            static async (badXref, parse, recovery, seed) =>
            {
                var content = parse ? $"unknown{seed}" : "q Q";
                var bytes = StructureDocuments.Build(string.Empty, "/Contents 4 0 R", MiniPdf.Stream(string.Empty, content));
                if (badXref)
                {
                    "startxxxx"u8.CopyTo(bytes.AsSpan(bytes.AsSpan().LastIndexOf("startxref"u8)));
                }

                var options = PdfCheckOptions.Default with { Recovery = recovery, ParseContent = parse, DecodeStreams = !parse, IgnoreXrefStreams = false };
                var direct = PdfDocumentCheck.Check(bytes, options);
                using var budget = FuzzInputs.Budget();
                var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
                try
                {
                    await File.WriteAllBytesAsync(path, bytes, budget.Token);
                    var fromFile = await PdfDocumentCheck.CheckAsync(path, options, budget.Token);
                    await Assert.That(fromFile.ObjectsChecked).IsEqualTo(direct.ObjectsChecked);
                    await Assert.That(fromFile.Faults.SequenceEqual(direct.Faults)).IsTrue();
                }
                finally
                {
                    File.Delete(path);
                }

                if (!recovery && badXref)
                {
                    await Assert.That(direct.PagesChecked).IsEqualTo(0);
                    await Assert.That(direct.Faults.Single().Code).IsEqualTo(PdfDiagnosticCode.BadStructure);
                    return;
                }

                using var doc = PdfDocumentReader.Open(bytes, null);
                var first = PdfDocumentCheck.Check(doc, options);
                var second = await PdfDocumentCheck.CheckAsync(doc, options, budget.Token);
                await Assert.That(first.Faults.SequenceEqual(second.Faults)).IsTrue();
                await Assert.That(first.PagesChecked).IsEqualTo(doc.PageCount);
                await Assert.That(first.StreamsChecked).IsEqualTo(parse ? 0 : 1);
                await Assert.That(first.IsClean).IsEqualTo(!parse && !badXref);
                await Assert.That(PdfDocumentCheck.WasRepaired(doc)).IsEqualTo(badXref);
                await Assert.That(PdfDocumentCheck.GetRepairs(doc).All(first.Faults.Contains)).IsTrue();
            },
            iter: Samples);

    /// <summary>A JPEG with no end marker is reported against the image stream, not its page.</summary>
    [Test]
    public void JpegDiagnosticsIdentifyTheStream() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).Sample(static (payload, complete) =>
        {
            const int image = 4;
            byte[] data = complete ? [.. payload, 0xFF, 0xD9] : [.. payload, 0];
            using var doc = StructureDocuments.Open(string.Empty, MiniPdf.Stream("/Filter /DCTDecode", Encoding.Latin1.GetString(data)));
            var report = PdfDocumentCheck.Check(doc, PdfCheckOptions.Default);
            return report.Faults.Any(static fault => fault.ObjectNumber == image && fault.Code == PdfDiagnosticCode.TruncatedStream) != complete;
        });
}
