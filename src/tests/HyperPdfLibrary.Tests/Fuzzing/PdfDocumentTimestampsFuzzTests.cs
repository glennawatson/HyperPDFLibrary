// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks timestamp reservations, retries and the signed byte range returned by a local authority.</summary>
public sealed class PdfDocumentTimestampsFuzzTests
{
    /// <summary>The number of local timestamp requests sampled.</summary>
    private const int Samples = 12;

    /// <summary>An underestimate causes a fresh request over the rebuilt file. Only that last imprint verifies.</summary>
    /// <param name="cancellationToken">Cancels making and checking the token.</param>
    /// <returns>The property run.</returns>
    [Test]
    public async Task TimestampCoversTheFinalReservation(CancellationToken cancellationToken)
    {
        using var authority = new TestTimestampAuthority(PdfSigning.SigningTime);
        await Gen.Select(Gen.Bool, Gen.Bool, Gen.OneOf(PdfDigestMethod.Sha256, PdfDigestMethod.Sha384, PdfDigestMethod.Sha512)).SampleAsync(
            async (under, explicitTime, digest) =>
            {
                var bytes = TestPdf.Create(1);
                using var document = PdfDocumentReader.Open(bytes, null);
                var client = new EstimatedClient(new TimestamperClient(authority), under ? 1 : 0);
                var options = new PdfSigningOptions { Timestamp = client, TimestampDigest = digest, Headroom = -1, VerifyOutput = true, SigningTime = explicitTime ? PdfSigning.SigningTime : null };
                var issued = authority.Issued;
                var signed = await PdfDocumentSigning.AddDocumentTimestampAsync(document, options, cancellationToken);
                var report = SigningFixtures.Validate(signed.Bytes, authority.Certificate).Single();
                await Assert.That(signed.Bytes.AsSpan().StartsWith(bytes)).IsTrue();
                await Assert.That(signed.Attempts).IsEqualTo(authority.Issued - issued);
                await Assert.That(signed.Attempts > 1).IsEqualTo(under);
                await Assert.That(signed.ContentsUsed <= signed.ContentsCapacity).IsTrue();
                await Assert.That(signed.Format).IsEqualTo(PdfSignatureFormat.Rfc3161);
                await Assert.That(signed.Digest).IsEqualTo(digest);
                await Assert.That(report.TimestampValid && report.CoversWholeDocument).IsTrue();
            },
            iter: Samples,
            threads: 1);
    }

    /// <summary>The last size error reports the reservation that failed, not the larger one that was never allocated.</summary>
    [Test]
    public void FinalAttemptReportsTheActualCapacity() =>
        Gen.Select(Gen.UShort, Gen.Byte).Sample(static (capacity, extra) =>
        {
            var needed = capacity + extra + 1;
            try
            {
                _ = PdfSigningEngine.RetryCapacity(needed, capacity, 0, PdfSigningEngine.MaxAttempts);
                return false;
            }
            catch (PdfException exception)
            {
                return exception.Error == PdfError.Format && exception.Message.Contains($"{needed} bytes but {capacity} were reserved", StringComparison.Ordinal);
            }
        });

    /// <summary>Supplies an independently chosen estimate for a real timestamp authority.</summary>
    /// <param name="inner">The local timestamp client.</param>
    /// <param name="estimate">The size advertised before the request.</param>
    private sealed class EstimatedClient(IPdfTimestampClient inner, int estimate) : IPdfTimestampClient
    {
        /// <inheritdoc/>
        public int EstimatedTokenSize => estimate;

        /// <inheritdoc/>
        public ValueTask<byte[]> TimestampAsync(ReadOnlyMemory<byte> hash, PdfDigestMethod digest, CancellationToken cancellationToken) =>
            inner.TimestampAsync(hash, digest, cancellationToken);
    }
}
