// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Opens generated files by every route: paths that cannot be read, streams, sources that fail part way and certificates.</summary>
public sealed class PdfDocumentOpeningFuzzTests
{
    /// <summary>The most pages generated.</summary>
    private const int MostPages = 3;

    /// <summary>More requests than opening any of the files makes.</summary>
    private const int Requests = 60;

    /// <summary>The longest random name.</summary>
    private const int LongestName = 12;

    /// <summary>The largest page cache generated.</summary>
    private const int LargestCache = 65_536;

    /// <summary>The bits of the test key.</summary>
    private const int KeyBits = 2048;

    /// <summary>The number of openings tried.</summary>
    private const int Samples = 300;

    /// <summary>The number of fault points tried.</summary>
    private const int FaultSamples = 1500;

    /// <summary>A random file name.</summary>
    private static readonly Gen<string> Names = Gen.Char['a', 'z'].Array[1, LongestName].Select(static letters => new string(letters));

    /// <summary>A path that cannot be opened as a file.</summary>
    private enum BadPath
    {
        /// <summary>No file of the name.</summary>
        Missing = 0,

        /// <summary>A folder.</summary>
        Folder = 1,

        /// <summary>A file in a folder that does not exist.</summary>
        MissingFolder = 2,

        /// <summary>A file under another file.</summary>
        UnderAFile = 3,
    }

    /// <summary>A way of opening a document.</summary>
    private enum Route
    {
        /// <summary>A path.</summary>
        Path = 0,

        /// <summary>A path with async I/O.</summary>
        PathLater = 1,

        /// <summary>A stream.</summary>
        Stream = 2,

        /// <summary>A stream with async I/O.</summary>
        StreamLater = 3,

        /// <summary>Bytes in memory.</summary>
        Bytes = 4,

        /// <summary>A certificate, which an unencrypted file does not use.</summary>
        Certificate = 5,

        /// <summary>No certificate.</summary>
        NoCertificate = 6,
    }

    /// <summary>A path that cannot be opened is reported as a file that could not be read, by both kinds of open.</summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task UnreadablePathsAreReported(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Enum<BadPath>(), Names, Gen.Enum<PdfSourceKind>(), Gen.Bool).SampleAsync(
            async (bad, name, kind, later) =>
            {
                var folder = Directory.CreateTempSubdirectory();
                try
                {
                    var file = Path.Combine(folder.FullName, "present");
                    await File.WriteAllBytesAsync(file, [], cancellationToken);
                    var path = bad switch
                    {
                        BadPath.Missing => Path.Combine(folder.FullName, $"{name}.pdf"),
                        BadPath.Folder => folder.FullName,
                        BadPath.MissingFolder => Path.Combine(folder.FullName, name, $"{name}.pdf"),
                        _ => Path.Combine(file, name),
                    };
                    var options = new PdfOpenOptions { Source = kind };
                    try
                    {
                        using var document = later
                            ? await PdfDocumentReader.OpenWithAsync(path, options, cancellationToken)
                            : Open(path, options);
                        return false;
                    }
                    catch (PdfException exception)
                    {
                        return exception.InnerException is IOException or UnauthorizedAccessException;
                    }
                }
                finally
                {
                    folder.Delete(true);
                }
            },
            iter: Samples);

    /// <summary>Every route opens the same pages, with or without supplied drawing services, and a certificate must be given.</summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>The property run.</returns>
    [Test]
    public async Task EveryRouteOpensTheSamePages(CancellationToken cancellationToken)
    {
        using var key = RSA.Create(KeyBits);
        using var certificate = new CertificateRequest("CN=Reader", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(TimeProvider.System.GetUtcNow(), TimeProvider.System.GetUtcNow().AddDays(1));
        await Gen.Select(Gen.Enum<Route>(), Gen.Int[1, MostPages], Gen.Enum<PdfSourceKind>(), Gen.Bool, Gen.Int[1, LargestCache]).SampleAsync(
            async (route, pages, kind, supplied, cache) =>
            {
                var bytes = TestPdf.Create(pages);
                var options = new PdfOpenOptions { Source = kind, CacheBytes = cache, DrawingServices = supplied ? new PdfDrawingServices(new()) : null };
                if (route == Route.NoCertificate)
                {
                    return NoCertificateIsRefused(bytes);
                }

                var folder = Directory.CreateTempSubdirectory();
                try
                {
                    var path = Path.Combine(folder.FullName, "generated.pdf");
                    await File.WriteAllBytesAsync(path, bytes, cancellationToken);
                    await using var stream = new MemoryStream(bytes);
                    using var document = route switch
                    {
                        Route.Path => Open(path, options),
                        Route.PathLater => await PdfDocumentReader.OpenWithAsync(path, options, cancellationToken),
                        Route.Stream => Open(stream, options),
                        Route.StreamLater => await PdfDocumentReader.OpenWithAsync(stream, options, cancellationToken),
                        Route.Certificate => PdfDocumentReader.OpenWithCertificate(bytes, certificate),
                        _ => PdfDocumentReader.OpenWith(bytes, options),
                    };
                    return document.PageCount == pages;
                }
                finally
                {
                    folder.Delete(true);
                }
            },
            iter: Samples,
            threads: 1);
    }

    /// <summary>
    /// A source that fails, or a cancellation, at any request while opening either has no effect or ends the open with that
    /// fault; nothing else escapes and a document that opens has its pages.
    /// </summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task FaultsWhileOpeningReachTheCaller(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MostPages], Gen.Int[1, Requests], Gen.Bool, Gen.Bool, Gen.Bool).SampleAsync(
            async (pages, at, cancel, later, owns) =>
            {
                using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                using var source = new PdfPrefetcherFuzzTests.DeferredSource(TestPdf.Create(pages)) { Accessed = FaultAt(at, cancel && later, cancelled) };
                try
                {
                    using var document = later
                        ? await PdfDocumentReader.OpenWithAsync(source, owns, PdfOpenOptions.Default, cancelled.Token)
                        : Open(source, owns);
                    source.Accessed = null;
                    return document.PageCount == pages;
                }
                catch (Exception ex) when (ex is OperationCanceledException or InvalidDataException or PdfException)
                {
                    return true;
                }
            },
            iter: FaultSamples);

    /// <summary>Opens a path with the blocking reader.</summary>
    /// <param name="path">The path.</param>
    /// <param name="options">The options.</param>
    /// <returns>The document.</returns>
    private static PdfDocument Open(string path, PdfOpenOptions options) => PdfDocumentReader.OpenWith(path, options);

    /// <summary>Opens a stream with the blocking reader.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="options">The options.</param>
    /// <returns>The document.</returns>
    private static PdfDocument Open(Stream stream, PdfOpenOptions options) => PdfDocumentReader.OpenWith(stream, options);

    /// <summary>Opens a source with the blocking reader.</summary>
    /// <param name="source">The source.</param>
    /// <param name="owns">Whether the document owns it.</param>
    /// <returns>The document.</returns>
    private static PdfDocument Open(PdfByteSource source, bool owns) => PdfDocumentReader.OpenWith(source, owns, PdfOpenOptions.Default);

    /// <summary>Determines whether opening bytes with no certificate is refused.</summary>
    /// <param name="bytes">The file.</param>
    /// <returns><see langword="true"/> when the argument is rejected.</returns>
    private static bool NoCertificateIsRefused(byte[] bytes)
    {
        try
        {
            using var document = PdfDocumentReader.OpenWithCertificate(bytes, null!);
            return false;
        }
        catch (ArgumentNullException)
        {
            return true;
        }
    }

    /// <summary>Makes a fault that happens at one request.</summary>
    /// <param name="at">The request, counting from one.</param>
    /// <param name="cancel">Whether to cancel rather than throw.</param>
    /// <param name="source">What is cancelled.</param>
    /// <returns>The action run before each request.</returns>
    private static Action FaultAt(int at, bool cancel, CancellationTokenSource source)
    {
        var count = 0;
        return () =>
        {
            count++;
            if (count != at)
            {
                return;
            }

            if (!cancel)
            {
                throw new InvalidDataException("The source failed.");
            }

            source.Cancel();
        };
    }
}
