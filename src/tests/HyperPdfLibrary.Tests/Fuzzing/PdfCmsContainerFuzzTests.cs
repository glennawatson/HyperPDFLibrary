// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks containers with no signer, with an unlisted curve, and with every kind of unusable timestamp.</summary>
public sealed class PdfCmsContainerFuzzTests
{
    /// <summary>The number of generated messages to sign, as each one makes a signature.</summary>
    private const int Samples = 8;

    /// <summary>The unsigned attribute holding a signature's RFC 3161 timestamp token.</summary>
    private const string TimestampTokenOid = "1.2.840.113549.1.9.16.2.14";

    /// <summary>The MD5 identifier, which no signature may use.</summary>
    private const string Md5Oid = "1.2.840.113549.2.5";

    /// <summary>The bytes of an MD5 imprint.</summary>
    private const int Md5Length = 16;

    /// <summary>The time the test authority states.</summary>
    private static readonly DateTimeOffset StampTime = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    /// <summary>A container that holds no signer is reported as missing one, whether or not its content is inside.</summary>
    [Test]
    public void ContainerWithoutSignersHasNoSigner() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).Sample(static (file, enveloped) =>
        {
            var format = enveloped ? PdfSignatureFormat.Pkcs7Sha1 : PdfSignatureFormat.Pkcs7Detached;
            return Verify(file, Unsigned(), format, null).Status == PdfCmsStatus.MissingSigner;
        });

    /// <summary>A signature on a curve the specification does not list is unsupported, though its digest still matches.</summary>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task UnlistedCurveIsUnsupported()
    {
        // Apple's cryptography only has the NIST curves, which are all listed, so this signer cannot be made there.
        return OperatingSystem.IsMacOS() ? Task.CompletedTask : FuzzInputs.Bytes.Where(static content => content.Length > 0).SampleAsync(
            static async file =>
            {
                using var key = ECDsa.Create(ECCurve.CreateFromValue("1.3.132.0.10"));
                var request = new CertificateRequest("CN=Unlisted", key, HashAlgorithmName.SHA256);
                using var certificate = request.CreateSelfSigned(StampTime.AddYears(-1), StampTime.AddYears(1));
                var cms = new SignedCms(new ContentInfo(file), true);
                var signer = new CmsSigner(certificate);
                _ = signer.SignedAttributes.Add(new Pkcs9SigningTime(StampTime.UtcDateTime));
                cms.ComputeSignature(signer, true);
                var result = Verify(file, cms.Encode(), PdfSignatureFormat.Pkcs7Detached, null);
                await Assert.That(result.Detail).Contains("cannot be checked");
                await Assert.That(result.Status).IsEqualTo(PdfCmsStatus.Unsupported);
                await Assert.That(result.DigestValid).IsTrue();
                await Assert.That(result.SignatureValid).IsFalse();
            },
            iter: Samples);
    }

    /// <summary>A signature's chain is checked at the time the caller gives.</summary>
    [Test]
    public void VerificationTimeIsUsedForTheChain() =>
        FuzzInputs.Bytes.Where(static content => content.Length > 0).Sample(
            static file =>
            {
                var cms = new SignedCms(new ContentInfo(file), true);
                cms.ComputeSignature(new(SignatureFixtures.Signer), true);
                var later = new DateTimeOffset(SignatureFixtures.Signer.NotAfter).AddYears(1);
                var now = Verify(file, cms.Encode(), PdfSignatureFormat.Pkcs7Detached, null);
                var expired = Verify(file, cms.Encode(), PdfSignatureFormat.Pkcs7Detached, later);
                return now.Chain is { IsTrusted: true } && expired.Chain is { IsTrusted: false } && expired.SignatureValid;
            },
            iter: Samples);

    /// <summary>A timestamp that cannot be read, or uses a refused digest, or names no certificate is reported as such.</summary>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task UnusableTimestampsAreReported() =>
        FuzzInputs.Bytes.Where(static content => content.Length > 0).SampleAsync(
            async file =>
            {
                using var authority = new TestTimestampAuthority(StampTime);
                using var bare = new TestTimestampAuthority(StampTime) { IncludeCertificate = false };
                var junk = await VerifyStamped(file, static _ => ValueTask.FromResult<byte[]>([0x05, 0x00]));
                var refused = await VerifyStamped(file, _ => authority.TimestampHashAsync(new byte[Md5Length], Md5Oid, CancellationToken.None));
                var anonymous = await VerifyStamped(file, signature => bare.TimestampAsync(signature, CancellationToken.None));
                await Assert.That(junk is { IsValid: false } && junk.Time == DateTimeOffset.MinValue).IsTrue();
                await Assert.That(refused is { IsValid: false, Status: not PdfCmsStatus.Checked }).IsTrue();
                await Assert.That(anonymous is { Chain: null, Authority: null }).IsTrue();
            },
            iter: Samples);

    /// <summary>A document timestamp with a refused digest is not checked, and one without a certificate has no chain.</summary>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task DocumentTimestampsAreReported() =>
        FuzzInputs.Bytes.SampleAsync(
            static async file =>
            {
                using var authority = new TestTimestampAuthority(StampTime);
                using var bare = new TestTimestampAuthority(StampTime) { IncludeCertificate = false };
                var refused = await authority.TimestampHashAsync(new byte[Md5Length], Md5Oid, CancellationToken.None);
                var good = await authority.TimestampAsync(file, CancellationToken.None);
                var anonymous = await bare.TimestampAsync(file, CancellationToken.None);
                var refusedResult = Verify(file, refused, PdfSignatureFormat.Rfc3161, null);
                var dated = Verify(file, good, PdfSignatureFormat.Rfc3161, StampTime);
                var unnamed = Verify(file, anonymous, PdfSignatureFormat.Rfc3161, null);
                await Assert.That(refusedResult is { Status: not PdfCmsStatus.Checked, DigestValid: false, SignatureValid: false }).IsTrue();
                await Assert.That(dated is { Status: PdfCmsStatus.Checked, Chain: not null, DigestValid: true }).IsTrue();
                await Assert.That(unnamed is { Signer: null, Chain: null }).IsTrue();
            },
            iter: Samples);

    /// <summary>Signs some bytes, adds a timestamp token made from the signature, and reports the timestamp.</summary>
    /// <param name="file">The signed bytes.</param>
    /// <param name="stamp">Makes the token from the signature value.</param>
    /// <returns>The timestamp the verifier reads.</returns>
    private static async ValueTask<PdfTimestampResult?> VerifyStamped(byte[] file, Func<byte[], ValueTask<byte[]>> stamp)
    {
        var cms = new SignedCms(new ContentInfo(file), true);
        cms.ComputeSignature(new(SignatureFixtures.Signer), true);
        var signer = cms.SignerInfos[0];
        signer.AddUnsignedAttribute(new(new Oid(TimestampTokenOid), await stamp(signer.GetSignature())));
        return Verify(file, cms.Encode(), PdfSignatureFormat.Pkcs7Detached, null).Timestamp;
    }

    /// <summary>Builds a signed data container with no signer at all.</summary>
    /// <returns>The DER container.</returns>
    private static byte[] Unsigned()
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier("1.2.840.113549.1.7.2");
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
            using (writer.PushSequence())
            {
                writer.WriteInteger(1);
                using (writer.PushSetOf())
                {
                    // No digest algorithm is named, as nothing is signed.
                }

                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier("1.2.840.113549.1.7.1");
                }

                using (writer.PushSetOf())
                {
                    // No signer.
                }
            }
        }

        return writer.Encode();
    }

    /// <summary>Checks a container with a range covering the supplied bytes.</summary>
    /// <param name="file">The bytes covered by the range.</param>
    /// <param name="encoded">The signature dictionary's contents.</param>
    /// <param name="format">The sub-filter.</param>
    /// <param name="at">The verification time, or null for now.</param>
    /// <returns>The result of checking the container.</returns>
    private static PdfCmsResult Verify(byte[] file, byte[] encoded, PdfSignatureFormat format, DateTimeOffset? at)
    {
        var field = new PdfSignatureField(1, encoded, [0, file.Length], string.Empty, string.Empty, null);
        var details = new PdfSignatureDetails(field, "signature", format, false, default, null, null, null, string.Empty, string.Empty, string.Empty, null, []);
        var options = new PdfSignatureValidationOptions { TrustedRoots = [SignatureFixtures.Signer], VerificationTime = at };
        var context = new CmsContext(PdfSecurityStore.Empty, [], options);
        using var source = new MemoryPdfByteSource(file);
        return PdfCmsVerifier.Verify(details, new(PdfByteRangeStatus.Valid, file.Length, file.Length, 0, true), source, context);
    }
}
