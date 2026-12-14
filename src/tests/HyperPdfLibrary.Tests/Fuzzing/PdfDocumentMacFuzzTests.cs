// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the document MAC report describes the original bytes, for memory and deferred sources.</summary>
public sealed class PdfDocumentMacFuzzTests
{
    /// <summary>The number of generated combinations of encryption and storage.</summary>
    private const int Samples = 12;

    /// <summary>An encrypted deferred source is prefetched, and a cached result still honours cancellation.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task CachedIntegrityAgreesWithOriginalBytes() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(
            static async (encrypted, tokenPresent, deferred) =>
            {
                var bytes = encrypted
                    ? MacPdf.Create(MacProtection.Standard(false, MacProtection.MacRequired), MacToken.Sha256, tokenPresent)
                    : StructureDocuments.Build(string.Empty, string.Empty);
                using PdfByteSource source = deferred ? new PdfPrefetcherFuzzTests.DeferredSource(bytes) : new MemoryPdfByteSource(bytes);
                var options = new PdfOpenOptions { Password = encrypted ? AesGcmPdf.UserPassword : null };
                using var budget = FuzzInputs.Budget();
                using var document = await PdfDocumentReader.OpenWithAsync(source, false, options, budget.Token, CancellationToken.None);
                var report = await PdfDocumentMac.GetIntegrityAsync(document, budget.Token);
                var protectedStatus = tokenPresent ? PdfMacStatus.Valid : PdfMacStatus.Missing;
                await Assert.That(report.Status).IsEqualTo(encrypted ? protectedStatus : PdfMacStatus.NotApplicable);
                await Assert.That(await PdfDocumentMac.GetIntegrityAsync(document, budget.Token)).IsSameReferenceAs(report);
                await Assert.That(Read(document)).IsSameReferenceAs(report);
                await budget.CancelAsync();
                await Assert.That(async () => await PdfDocumentMac.GetIntegrityAsync(document, budget.Token)).Throws<OperationCanceledException>();
            },
            iter: Samples);

    /// <summary>Reads through the synchronous entry point.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The integrity report.</returns>
    private static PdfMacReport Read(PdfDocument document) => PdfDocumentMac.GetIntegrity(document);
}
