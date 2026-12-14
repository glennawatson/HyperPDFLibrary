// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Pdf20;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Pdf20;
using HyperPdfLibrary.Tests.Rendering;
using HyperPdfLibrary.Tests.Syntax;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks conversion through all stream APIs, including preservation of source pages and refusal without output.</summary>
public sealed class Pdf20ConverterFuzzTests
{
    /// <summary>The number of generated option and stream combinations per set of files.</summary>
    private const int Samples = 6;

    /// <summary>Gets sample constructors for independent changes that leave a PDF representable in version 2.0.</summary>
    private static readonly Func<byte[]>[] Convertible =
    [
        Pdf20TestPdf.Plain, Pdf20TestPdf.InfoOnly, Pdf20TestPdf.InfoDisagreesWithXmp, Pdf20TestPdf.HybridForm,
        Pdf20TestPdf.DeprecatedEntries, Pdf20TestPdf.PrintFieldAttribute, Pdf20TestPdf.DeprecatedFillOperator,
        Pdf20TestPdf.ShortIdentifier, static () => Pdf20TestPdf.NeedsRendering(false), static () => Pdf20TestPdf.Permissions("UR3"),
    ];

    /// <summary>Gets sample constructors for features that cannot be silently discarded.</summary>
    private static readonly Func<byte[]>[] Refused =
    [
        Pdf20TestPdf.XfaOnly, static () => Pdf20TestPdf.NeedsRendering(true),
        static () => Pdf20TestPdf.Unkeepable("movie"), static () => Pdf20TestPdf.Unkeepable("sound"),
        static () => Pdf20TestPdf.Unkeepable("trapnet"), static () => Pdf20TestPdf.Unkeepable("soundaction"),
        static () => Pdf20TestPdf.Unkeepable("transfer"), static () => Pdf20TestPdf.Unkeepable("opi"),
        static () => Pdf20TestPdf.Unkeepable("separations"),
    ];

    /// <summary>Successful conversions preserve pages and refusals leave the output stream untouched.</summary>
    /// <param name="cancellationToken">Cancels conversion.</param>
    /// <returns>The property task.</returns>
    [Test]
    public Task ConversionPreservesSourceAndPages(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Bool, Gen.Bool).SampleAsync(
            async (signatures, encryption) =>
            {
                var options = new Pdf20ConversionOptions(signatures, encryption);
                foreach (var create in Convertible)
                {
                    await Verify(create(), options, true, cancellationToken);
                }

                foreach (var create in Refused)
                {
                    await Verify(create(), options, false, cancellationToken);
                }

                await Verify(ConversionTestPdf.Signed(), options, signatures, cancellationToken);
                await Verify(EncryptedFixture.Build(), options, encryption, cancellationToken);
            },
            iter: Samples);

    /// <summary>The two synchronous default overloads report the same reasons and produce the same size file.</summary>
    [Test]
    public void DefaultOverloadsAgree() =>
        Gen.Bool.Sample(
            static needed =>
            {
                using var document = PdfDocumentReader.Open(Pdf20TestPdf.NeedsRendering(needed), null);
                using var first = new MemoryStream();
                using var second = new MemoryStream();
                var sync = Pdf20Converter.SaveAsPdf20(document, first);
                var cancellable = Pdf20Converter.SaveAsPdf20(document, second, CancellationToken.None);
                return sync.Converted == !needed && sync.Problems.SequenceEqual(cancellable.Problems)
                    && sync.Changes.SequenceEqual(cancellable.Changes) && first.Length == second.Length;
            },
            iter: Samples);

    /// <summary>Version prefixes, page count mismatches and non-date Info entries all prevent returning the file.</summary>
    [Test]
    public void WrittenCopyMustPassEveryCheck() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (pageCountMatches, infoIsDate, carriageReturn) =>
            {
                foreach (var version in new[] { "1.7", "2.0", "2.01" })
                {
                    var pdf = ConformancePdf.Page();
                    pdf.Version = version;
                    pdf.TrailerEntries = infoIsDate ? "/Info << /ModDate (D:2020) >>" : "/Info << /Producer (Writer) >>";
                    var bytes = pdf.ToBytes();
                    if (carriageReturn)
                    {
                        bytes[Array.IndexOf(bytes, (byte)'\n')] = (byte)'\r';
                    }

                    using var document = PdfDocumentReader.Open(bytes, null);
                    var session = new Pdf20ConversionSession(document, CancellationToken.None);
                    var checkedCopy = Pdf20Converter.CheckWritten(session, bytes, pageCountMatches ? document.PageCount : document.PageCount + 1);
                    var expected = version == "2.0" && pageCountMatches && infoIsDate;
                    if (checkedCopy.Result.Converted != expected || (checkedCopy.File == bytes) != expected || session.HasProblems == expected)
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>Converting from a seekable stream gives the same pages as converting from bytes.</summary>
    /// <param name="cancellationToken">Cancels stream reads and conversion.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task StreamBackedConversionPreservesPages(CancellationToken cancellationToken) =>
        Gen.Bool.SampleAsync(
            async info =>
            {
                await using var stream = new MemoryStream(info ? Pdf20TestPdf.InfoOnly() : Pdf20TestPdf.Plain());
                using var document = await PdfDocumentReader.OpenAsync(stream, null, cancellationToken);
                await using var output = new MemoryStream();
                var result = await Pdf20Converter.SaveAsPdf20Async(document, output, cancellationToken);
                await Assert.That(result.Converted).IsTrue();
                using var copy = PdfDocumentReader.Open(output.ToArray(), null);
                await Assert.That(copy.PageCount).IsEqualTo(document.PageCount);
            },
            iter: Samples);

    /// <summary>Conversion prefetches a large stream-backed file before taking its private revision.</summary>
    /// <param name="cancellationToken">Cancels reading and conversion.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task LargeSourcesArePrefetched(CancellationToken cancellationToken) =>
        Gen.Byte.SampleAsync(
            async extra =>
            {
                const int PaddingPages = 8;
                var pdf = new RenderTestPdf(1, 1) { Content = "q Q" };
                _ = pdf.AddStream(string.Empty, new byte[(PaddingPages * StreamPdfByteSource.PageSize) + extra]);
                await using var stream = new MemoryStream(pdf.ToBytes());
                using var document = await PdfDocumentReader.OpenWithAsync(stream, new() { CacheBytes = StreamPdfByteSource.PageSize }, cancellationToken);
                await Assert.That(document.Objects.Source.NeedsPrefetch).IsTrue();
                await using var output = new MemoryStream();
                var result = await Pdf20Converter.SaveAsPdf20Async(document, output, cancellationToken);
                await Assert.That(result.Converted).IsTrue();
                using var copy = PdfDocumentReader.Open(output.ToArray(), null);
                await Assert.That(copy.PageCount).IsEqualTo(1);
            },
            iter: Samples);

    /// <summary>A cached catalog is not enough to save a file whose underlying revision can no longer be read.</summary>
    [Test]
    public void UnreadableRevisionLeavesDestinationEmpty() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (value, trailer) =>
        {
            const int XrefSize = 2;
            var bytes = trailer ? new RawPdf().Object(1, $"{value}").Table(XrefSize, string.Empty).ToArray() : new byte[] { value };
            var store = new PdfObjectStore(new MemoryPdfByteSource(bytes), true, new() { Trailer = new(null) }) { Catalog = new(null) };
            using var document = new PdfDocument(store, null);
            using var destination = new MemoryStream();
            var result = Pdf20Converter.SaveAsPdf20(document, destination);
            return !result.Converted && result.Problems.Single().Clause == "7.5" && destination.Length == 0 && !store.Source.IsDisposed;
        });

    /// <summary>Verifies the outcome and that the source is unchanged even when signatures or encryption may be removed.</summary>
    /// <param name="file">The original file.</param>
    /// <param name="options">What the conversion may discard.</param>
    /// <param name="expected">Whether the output should be written.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    /// <returns>The verification task.</returns>
    private static async Task Verify(byte[] file, Pdf20ConversionOptions options, bool expected, CancellationToken cancellationToken)
    {
        using var source = PdfDocumentReader.Open(file, string.Empty);
        var version = source.Objects.Version;
        var encrypted = source.IsEncrypted;
        var pages = source.PageCount;
        await using var output = new MemoryStream();
        var result = options == Pdf20ConversionOptions.Default
            ? await Pdf20Converter.SaveAsPdf20Async(source, output, cancellationToken)
            : await Pdf20Converter.SaveAsPdf20Async(source, output, options, cancellationToken);
        await Assert.That(result.Converted).IsEqualTo(expected);
        await Assert.That(source.Objects.Version).IsEqualTo(version);
        await Assert.That(source.IsEncrypted).IsEqualTo(encrypted);
        if (expected)
        {
            using var copy = PdfDocumentReader.Open(output.ToArray(), null);
            await Assert.That(copy.Objects.Version).IsEqualTo("2.0");
            await Assert.That(copy.PageCount).IsEqualTo(pages);
        }
        else
        {
            await Assert.That(output.Length).IsEqualTo(0);
            await Assert.That(Array.TrueForAll(result.Problems, static note => note.Clause.Length > 0 && note.Specification.Length > 0 && note.Description.Length > 0)).IsTrue();
        }
    }
}
