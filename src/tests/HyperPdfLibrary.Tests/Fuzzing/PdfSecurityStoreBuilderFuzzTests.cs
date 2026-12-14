// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Signatures;
using HyperPdfLibrary.Tests.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that incremental security store updates preserve the signed bytes and reuse stored validation items.</summary>
public sealed class PdfSecurityStoreBuilderFuzzTests
{
    /// <summary>The number of signed documents in each property run.</summary>
    private const int Samples = 12;

    /// <summary>Adding a certificate twice stores it once; only requested validation entries are written.</summary>
    /// <param name="cancellationToken">Cancels signing or writing.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task RepeatedUpdatesReuseTheSameCertificate(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).SampleAsync(
            async (firstVri, secondVri, field) =>
            {
                using var original = PdfDocumentReader.Open(SignatureFixtures.Blank(), null);
                var options = new PdfSigningOptions { NewFieldName = $"Review{field}", SigningTime = SigningFixtures.Time };
                var signed = PdfDocumentSigning.Sign(original, options, new(SignatureFixtures.Signer));
                using var document = PdfDocumentReader.Open(signed.Bytes, null);
                var records = await PdfDocumentSigning.CollectValidationDataAsync(document, new OfflineSource(), cancellationToken);
                var record = records.Single();
                var first = await PdfDocumentSigning.AddValidationDataAsync(document, records, firstVri, cancellationToken);
                using var withFirst = PdfDocumentReader.Open(first.Bytes, null);
                var second = await PdfDocumentSigning.AddValidationDataAsync(withFirst, [record, record], secondVri, cancellationToken);
                using var final = PdfDocumentReader.Open(second.Bytes, null);
                var store = PdfDocumentSignatureValidation.GetSecurityStore(final);
                await Assert.That(second.Bytes.AsSpan().StartsWith(first.Bytes)).IsTrue();
                await Assert.That(store.Certificates.Single().AsSpan().SequenceEqual(SignatureFixtures.Signer.RawData)).IsTrue();
                await Assert.That(store.HasRevocationData).IsFalse();
                await Assert.That(store.FindVri(record.Contents, record.Contents.Length) is not null).IsEqualTo(firstVri || secondVri);
                await Assert.That(SignatureFixtures.ValidateSingle(second.Bytes).SignatureValid).IsTrue();
            },
            iter: Samples);

    /// <summary>An archive timestamp protects the finished revision and does not invalidate the signer's earlier revision.</summary>
    /// <param name="cancellationToken">Cancels signing or timestamping.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task ArchiveTimestampProtectsTheFinishedRevision(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Bool, Gen.OneOf(PdfDigestMethod.Sha256, PdfDigestMethod.Sha384, PdfDigestMethod.Sha512)).SampleAsync(
            async (stampSignature, digest) =>
            {
                using var authority = new TestTimestampAuthority(SigningFixtures.Time);
                var client = new TimestamperClient(authority);
                using var original = PdfDocumentReader.Open(SignatureFixtures.Blank(), null);
                var options = new PdfSigningOptions { Format = PdfSignatureFormat.CadesDetached, TimestampDigest = digest, SigningTime = SigningFixtures.Time };
                var signer = new PdfCertificateSigner(SignatureFixtures.Signer);
                var signed = await PdfDocumentSigning.SignAsync(original, options with { Timestamp = stampSignature ? client : null }, signer, cancellationToken);
                using var signedDocument = PdfDocumentReader.Open(signed.Bytes, null);
                var archived = await PdfDocumentSigning.AddDocumentTimestampAsync(signedDocument, options with { Timestamp = client }, cancellationToken);
                var reports = SigningFixtures.Validate(archived.Bytes, SignatureFixtures.Signer, authority.Certificate);
                await Assert.That(archived.Bytes.AsSpan().StartsWith(signed.Bytes)).IsTrue();
                await Assert.That(reports[0].SignatureValid).IsTrue();
                await Assert.That(reports[^1].Signature.IsDocumentTimestamp).IsTrue();
                await Assert.That(reports[^1].CoversWholeDocument).IsTrue();
                await Assert.That(reports[^1].TimestampValid).IsTrue();
            },
            iter: Samples);

    /// <summary>An offline source with no certificates or revocation information beyond those in the signature.</summary>
    private sealed class OfflineSource : IPdfRevocationSource
    {
        /// <inheritdoc/>
        public ValueTask<byte[]?> GetOcspResponseAsync(byte[] certificate, byte[] issuer, CancellationToken cancellationToken) => ValueTask.FromResult<byte[]?>(null);

        /// <inheritdoc/>
        public ValueTask<byte[]?> GetCrlAsync(byte[] certificate, CancellationToken cancellationToken) => ValueTask.FromResult<byte[]?>(null);

        /// <inheritdoc/>
        public ValueTask<byte[]?> GetIssuerAsync(byte[] certificate, CancellationToken cancellationToken) =>
            ValueTask.FromResult(certificate.AsSpan().SequenceEqual(SignatureFixtures.Signer.RawData) ? certificate : null);
    }
}
