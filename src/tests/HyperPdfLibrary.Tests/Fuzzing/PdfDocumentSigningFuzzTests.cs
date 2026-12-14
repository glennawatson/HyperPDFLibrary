// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Cryptography.Pkcs;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.Tests.Signatures;
using HyperPdfLibrary.Tests.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the preview and the signed revision against a separate CMS verifier.</summary>
public sealed class PdfDocumentSigningFuzzTests
{
    /// <summary>The number of documents signed in each run.</summary>
    private const int Samples = 48;

    /// <summary>Gets the RSA digests available on all supported desktop platforms.</summary>
    private static Gen<PdfDigestMethod> Digests { get; } = Gen.OneOf(PdfDigestMethod.Sha256, PdfDigestMethod.Sha384, PdfDigestMethod.Sha512);

    /// <summary>For generated field options, both signing flows preserve the input and produce the advertised format and digest.</summary>
    /// <param name="cancellationToken">Cancels signing.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task SignedRevisionMatchesPreview(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int, Digests, Gen.OneOf(PdfSignatureFormat.Pkcs7Detached, PdfSignatureFormat.CadesDetached), Gen.Bool, Gen.Bool, Gen.Enum<PdfMdpPermission>())
            .SampleAsync(
                async (number, digest, format, existing, split, permission) =>
                {
                    var file = existing ? SigningFixtures.WithEmptyField(string.Empty) : SignatureFixtures.Blank();
                    var reason = string.Create(CultureInfo.InvariantCulture, $"Review ({number})");
                    var options = PdfSigningOptions.Default with
                    {
                        FieldName = existing ? "Approval" : null,
                        NewFieldName = existing ? null : string.Create(CultureInfo.InvariantCulture, $"Approval_{number}"),
                        SigningTime = SigningFixtures.Time,
                        Reason = reason,
                        Location = "Office",
                        Digest = digest,
                        Format = format,
                        Certification = permission,
                    };
                    using var document = PdfDocumentReader.Open(file, null);
                    var signer = new PdfCertificateSigner(SignatureFixtures.Signer, usePss: split);
                    var preview = PdfDocumentSigning.Preview(document, options, signer.Identity);
                    await Assert.That(preview.CanSign).IsTrue();
                    await Assert.That(preview.IsNewField).IsEqualTo(!existing);
                    await Assert.That(preview.LaterChanges).IsNotEmpty();
                    var signed = split
                        ? await CompletePreparedAsync(document, options, signer, cancellationToken)
                        : await PdfDocumentSigning.SignAsync(document, options, signer, cancellationToken);
                    await Assert.That(signed.Bytes.AsSpan().StartsWith(file)).IsTrue();
                    await Assert.That(signed.FieldName).IsEqualTo(preview.FieldName);
                    await Assert.That(signed.Digest).IsEqualTo(digest);
                    await Assert.That(signed.Format).IsEqualTo(format);
                    var content = SigningFixtures.SignedBytes(signed.Bytes, out var container);
                    var cms = new SignedCms(new ContentInfo(content), detached: true);
                    cms.Decode(container);
                    cms.CheckSignature(verifySignatureOnly: true);
                    var report = SignatureFixtures.ValidateSingle(signed.Bytes);
                    await Assert.That(report.CoversWholeDocument).IsTrue();
                    await Assert.That(report.DigestValid).IsTrue();
                    await Assert.That(report.SignatureValid).IsTrue();
                    await Assert.That(report.Signature.Field.Reason).IsEqualTo(reason);
                },
                iter: Samples);

    /// <summary>Prepares the signed attributes and completes a detached signature in separate operations.</summary>
    /// <param name="document">The document to sign.</param>
    /// <param name="options">The signing options.</param>
    /// <param name="signer">The key and identity.</param>
    /// <param name="cancellationToken">Cancels signing.</param>
    /// <returns>The signed file.</returns>
    private static async Task<PdfSigningResult> CompletePreparedAsync(PdfDocument document, PdfSigningOptions options, PdfCertificateSigner signer, CancellationToken cancellationToken)
    {
        var pending = await PdfDocumentSigning.PrepareAsync(document, options, signer.Identity, cancellationToken);
        var signature = await signer.SignAsync(pending.SignedAttributes, pending.Digest, cancellationToken);
        return await PdfDocumentSigning.CompleteAsync(pending, signature, cancellationToken);
    }
}
