// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Tests.Editing;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares stream, file, source and byte-array opens and checks their ownership contract.</summary>
public sealed class PdfDocumentReaderFuzzTests
{
    /// <summary>The number of on-disk samples.</summary>
    private const int Samples = 12;

    /// <summary>All reader overloads see the same pages, and disposing the document does not take the caller's stream.</summary>
    /// <returns>The generated open operations.</returns>
    [Test]
    public Task SourcesHaveTheSamePagesAndOwnership() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Pick(Enum.GetValues<PdfSourceKind>())),
            Gen.Int[1, Samples])).SampleAsync(
            static async (password, kind, count) =>
            {
                using var budget = FuzzInputs.Budget();
                var bytes = EditingTestDocuments.CreateFlat(count);
                var credential = password ? EncryptionTestFiles.OwnerPassword : null;
                var options = PdfOpenOptions.Default with { Password = credential, Source = kind, CancellationToken = budget.Token };
                var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
                try
                {
                    await File.WriteAllBytesAsync(path, bytes, budget.Token);
                    await using var stream = new MemoryStream(bytes);
                    using (var doc = await PdfDocumentReader.OpenAsync(stream, credential, budget.Token))
                    {
                        await Assert.That(doc.PageCount).IsEqualTo(count);
                    }

                    await Assert.That(stream.CanRead).IsTrue();
                    using var memory = await PdfDocumentReader.OpenAsync(bytes, credential, budget.Token);
                    using var withOptions = await PdfDocumentReader.OpenWithAsync(path, options, CancellationToken.None);
                    using var file = await PdfDocumentReader.OpenAsync(path, credential, budget.Token);
                    await Assert.That(memory.PageCount + withOptions.PageCount + file.PageCount).IsEqualTo(count + count + count);
                    await Assert.That(ReadSynchronously(path, stream, credential, options, count)).IsTrue();
                }
                finally
                {
                    File.Delete(path);
                }

                await Assert.That(async () => await PdfDocumentReader.OpenWithAsync(path, options, budget.Token)).Throws<PdfException>();
                await Assert.That(async () => await PdfDocumentReader.OpenWithAsync(path, null!, CancellationToken.None)).Throws<ArgumentNullException>();
            },
            iter: Samples);

    /// <summary>Only an owned source is disposed when opening fails or its document closes.</summary>
    /// <returns>The generated success and failure cases.</returns>
    [Test]
    public Task OpenWithSourceRespectsOwnership() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(static async (owned, valid, cancellable) =>
        {
            using var budget = FuzzInputs.Budget();
            using var source = new PdfPrefetcherFuzzTests.DeferredSource(valid ? EditingTestDocuments.CreateFlat(1) : []);
            var token = cancellable ? budget.Token : CancellationToken.None;
            if (valid)
            {
                using var doc = await PdfDocumentReader.OpenWithAsync(source, owned, PdfOpenOptions.Default, token);
                await Assert.That(doc.PageCount).IsEqualTo(1);
            }
            else
            {
                await Assert.That(async () => await PdfDocumentReader.OpenWithAsync(source, owned, PdfOpenOptions.Default, token)).Throws<PdfException>();
            }

            await Assert.That(source.IsDisposed).IsEqualTo(owned);
            await Assert.That(async () => await PdfDocumentReader.OpenWithAsync(source, owned, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        });

    /// <summary>Certificate opens authenticate the same recipient whether reading bytes or a file.</summary>
    /// <returns>The generated encrypted files.</returns>
    [Test]
    public Task RecipientCertificateReadsBothSources() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(
            static async (modern, metadata) =>
            {
                using var budget = FuzzInputs.Budget();
                var recipient = SignatureFixtures.Signer;
                var bytes = PublicKeyPdf.Encrypted(modern ? PublicKeyCipher.Aes256 : PublicKeyCipher.Aes128, -1, metadata, recipient);
                var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
                try
                {
                    await File.WriteAllBytesAsync(path, bytes, budget.Token);
                    using var memory = PdfDocumentReader.OpenWithCertificate(bytes, recipient);
                    using var file = PdfDocumentReader.OpenWithCertificate(path, recipient);
                    await Assert.That(file.IsEncrypted).IsTrue();
                    await Assert.That(file.PageCount).IsEqualTo(memory.PageCount);
                }
                finally
                {
                    File.Delete(path);
                }
            },
            iter: Samples);

    /// <summary>Reads the same file using the synchronous entry points.</summary>
    /// <param name="path">The path of the generated PDF.</param>
    /// <param name="stream">Its bytes.</param>
    /// <param name="password">The optional password.</param>
    /// <param name="options">The file source options.</param>
    /// <param name="count">The expected page count.</param>
    /// <returns>Whether all the pages were located.</returns>
    private static bool ReadSynchronously(string path, Stream stream, string? password, PdfOpenOptions options, int count)
    {
        using var fromPath = PdfDocumentReader.Open(path, password);
        using var fromStream = PdfDocumentReader.Open(stream, password);
        using var configured = PdfDocumentReader.OpenWith(path, options);
        return fromPath.PageCount == count && fromStream.PageCount == count && configured.PageCount == count;
    }
}
