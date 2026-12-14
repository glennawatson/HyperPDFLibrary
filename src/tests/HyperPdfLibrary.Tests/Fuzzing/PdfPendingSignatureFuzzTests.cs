// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.Tests.Signatures;
using HyperPdfLibrary.Tests.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks retries and one-time completion of prepared signatures using a local test certificate.</summary>
public sealed class PdfPendingSignatureFuzzTests
{
    /// <summary>The number of documents to prepare.</summary>
    private const int Samples = 12;

    /// <summary>A value that does not fit never consumes the pending operation. Either completion method can finish it afterwards, just once.</summary>
    /// <param name="cancellationToken">Cancels preparation and completion.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task RetryRetainsFormatAndField(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).SampleAsync(
            async (suffix, cades, external) =>
            {
                var format = cades ? PdfSignatureFormat.CadesDetached : PdfSignatureFormat.Pkcs7Detached;
                var field = $"Approval{suffix}";
                var options = PdfSigningOptions.Default with { Format = format, NewFieldName = field, SigningTime = SigningFixtures.Time };
                var bytes = SignatureFixtures.Blank();
                using var document = PdfDocumentReader.Open(bytes, null);
                var signer = new PdfCertificateSigner(SignatureFixtures.Signer);
                var preview = PdfDocumentSigning.Preview(document, options);
                var pending = await PdfDocumentSigning.PrepareAsync(document, options, signer.Identity, cancellationToken);
                await Assert.That(preview.FieldName).IsEqualTo(field);
                await Assert.That(pending.FieldName).IsEqualTo(field);
                await Assert.That(pending.Format).IsEqualTo(format);
                var tooLarge = new byte[pending.ContentsCapacity + suffix + 1];
                _ = await Assert.That(async () => await PdfDocumentSigning.CompleteWithContainerAsync(pending, tooLarge, cancellationToken)).Throws<PdfException>();
                var value = await signer.SignAsync(pending.SignedAttributes, pending.Digest, cancellationToken);
                var cms = PdfCmsBuilder.Assemble(pending.Spec, pending.SignedAttributes, value, []);
                var finished = external
                    ? await PdfDocumentSigning.CompleteWithContainerAsync(pending, cms, cancellationToken)
                    : await PdfDocumentSigning.CompleteAsync(pending, value, cancellationToken);
                await Assert.That(finished.ContentsUsed).IsEqualTo(cms.Length);
                await Assert.That(finished.ContentsCapacity).IsEqualTo(pending.ContentsCapacity);
                await Assert.That(finished.Bytes.AsSpan().StartsWith(bytes)).IsTrue();
                _ = await Assert.That(async () => await PdfDocumentSigning.CompleteAsync(pending, value, cancellationToken)).Throws<InvalidOperationException>();
            },
            iter: Samples);
}
