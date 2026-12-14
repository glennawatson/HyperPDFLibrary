// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Writing;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks compact saves against the source stream and compares the public output paths.</summary>
public sealed class PdfCompactWriterFuzzTests
{
    /// <summary>The number of source and layout combinations written by each run.</summary>
    private const int Samples = 64;

    /// <summary>A refused rewrite never appends a partial document to an existing destination.</summary>
    /// <param name="cancellationToken">Cancels the asynchronous save.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task RefusedRewriteLeavesDestinationUntouched(CancellationToken cancellationToken) =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool).SampleAsync(
            async (prefix, asynchronous, packed) =>
            {
                using var store = StoreOpening.Open(TestPdf.Create(1), null);
                store.Catalog.Set(KnownName.Perms, PdfValue.FromDictionary(new(store)));
                var options = new PdfCompactOptions(packed, false);
                var report = new PdfSaveReport();
                await using var destination = new MemoryStream();
                await destination.WriteAsync(prefix, cancellationToken);
                if (asynchronous)
                {
                    _ = await Assert.That(() => PdfCompactWriter.SaveAsync(store, options, destination, report, cancellationToken)).Throws<PdfException>();
                }
                else
                {
                    _ = await Assert.That(() => PdfCompactWriter.Save(store, options, destination, report)).Throws<PdfException>();
                }

                await Assert.That(destination.ToArray().AsSpan().SequenceEqual(prefix)).IsTrue();
            },
            iter: Samples);

    /// <summary>Stream filters and object packing change the file layout, not its contents or its reproducibility.</summary>
    /// <param name="cancellationToken">Cancels file writes.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task EveryDestinationReopensWithTheSameStreams(CancellationToken cancellationToken) =>
        Gen.Select(FuzzInputs.Bytes, Gen.Enum<PdfStreamMode>(), Gen.Enum<PdfStreamEncoding>(), Gen.Bool, Gen.Bool, Gen.Bool).SampleAsync(
            async (data, mode, encoding, packed, filtered, keepOrphan) =>
            {
                var stream = filtered ? MiniPdf.Stream("/Filter /ASCIIHexDecode", $"{Convert.ToHexString(data)}>") : MiniPdf.Stream(string.Empty, Encoding.Latin1.GetString(data));
                var source = MiniPdf.Build(
                    "<< /Type /Catalog /Pages 2 0 R /Payload 4 0 R >>",
                    "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
                    stream,
                    MiniPdf.Stream("/Orphan true", "not referenced"));
                using var store = StoreOpening.Open(source, null);
                var options = (packed ? PdfCompactOptions.Default : PdfCompactOptions.Classic) with
                {
                    Reproducible = true,
                    MinimumVersion = PdfVersion.Pdf20,
                    KeepUnreferenced = keepOrphan,
                    StreamMode = mode,
                    RecompressEncoding = encoding,
                };
                var array = PdfCompactWriter.Save(store, options);
                var pooled = SaveToBuffer(store, options);
                await using var sync = new MemoryStream();
                await using var asynchronous = new MemoryStream();
                var report = new PdfSaveReport();
                if (filtered)
                {
                    PdfCompactWriter.Save(store, options, sync, report);
                    await PdfCompactWriter.SaveAsync(store, options, asynchronous, report, cancellationToken);
                }
                else
                {
                    PdfCompactWriter.Save(store, options, sync);
                    await PdfCompactWriter.SaveAsync(store, options, asynchronous, cancellationToken);
                }

                using var reopened = StoreOpening.Open(array, null);
                var written = reopened.Catalog.GetStream(reopened.Names.Intern("Payload"u8))!;
                var orphan = reopened.Names.Intern("Orphan"u8);
                await Assert.That(written.DecodeToArray(cancellationToken).AsSpan().SequenceEqual(data)).IsTrue();
                await Assert.That(WriterStreams.Find(reopened, s => s.Dictionary.ContainsKey(orphan)) is not null).IsEqualTo(keepOrphan);
                await Assert.That(WriterStreams.Header(array)).IsEqualTo("%PDF-2.0");
                await Assert.That(array.AsSpan().SequenceEqual(pooled)).IsTrue();
                await Assert.That(array.AsSpan().SequenceEqual(sync.ToArray())).IsTrue();
                await Assert.That(array.AsSpan().SequenceEqual(asynchronous.ToArray())).IsTrue();
                await Assert.That(report.Failure).IsNull();
            },
            iter: Samples);

    /// <summary>Saves the source into the caller's pool and returns its written bytes.</summary>
    /// <param name="store">The source.</param>
    /// <param name="options">The save layout.</param>
    /// <returns>The complete file.</returns>
    private static byte[] SaveToBuffer(PdfObjectStore store, in PdfCompactOptions options)
    {
        var buffer = default(PooledBuffer);
        try
        {
            PdfCompactWriter.Save(store, options, ref buffer);
            return buffer.ToArray();
        }
        finally
        {
            buffer.Dispose();
        }
    }
}
