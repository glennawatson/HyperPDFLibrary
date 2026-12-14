// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the offline revocation result against issuer-signed CRLs and OCSP responses.</summary>
public sealed class PdfRevocationCheckerFuzzTests
{
    /// <summary>The response type identifier for a basic response.</summary>
    private const string BasicOid = "1.3.6.1.5.5.7.48.1.1";

    /// <summary>The number of independent serial numbers and statuses to check.</summary>
    private const int Samples = 32;

    /// <summary>Only the identified certificate has a known status; revoked wins if the two signed sources disagree.</summary>
    [Test]
    public void IssuerSignedSourcesMustIdentifyTheLeaf()
    {
        using var key = PdfTestKeys.CreateEcdsa();
        using var otherKey = PdfTestKeys.CreateEcdsa();
        using var issuer = Authority(key);
        using var other = Authority(otherKey);
        var time = PdfSigning.SigningTime;
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(Check, iter: Samples, threads: 1);

        bool Check(byte serial, bool revokedInCrl, bool revokedInResponse)
        {
            var request = new CertificateRequest("CN=Leaf", otherKey, HashAlgorithmName.SHA256);
            using var leaf = request.Create(issuer, time, time.AddDays(1), [1, serial]);
            var basic = OcspResponses.Build(key, issuer, leaf, time, revokedInResponse);
            var lists = new CertificateRevocationListBuilder();
            lists.AddEntry(new byte[] { 0x7F, serial }, time);
            if (revokedInCrl)
            {
                lists.AddEntry(leaf, time);
            }

            var list = lists.Build(issuer, BigInteger.One, time.AddDays(1), HashAlgorithmName.SHA256, null, time);
            var crlOnly = PdfSecurityStore.Empty with { Crls = [list] };
            var ocspOnly = PdfSecurityStore.Empty with { OcspResponses = [basic] };
            var combined = crlOnly with { OcspResponses = [Wrap(basic, BasicOid)] };
            var otherResponse = OcspResponses.Build(otherKey, other, leaf, time, revokedInResponse);
            return Status(crlOnly) == Expected(revokedInCrl) && Status(ocspOnly) == Expected(revokedInResponse)
                && Status(combined) == Expected(revokedInCrl || revokedInResponse)
                && Status(ocspOnly with { OcspResponses = [Wrap(basic, "1.2.3")] }) == PdfRevocationStatus.Unknown
                && Status(ocspOnly with { OcspResponses = [otherResponse] }) == PdfRevocationStatus.Unknown
                && PdfRevocationChecker.Check(leaf, other, crlOnly) == PdfRevocationStatus.Unknown
                && PdfRevocationChecker.Check(leaf, null, combined) == PdfRevocationStatus.Unknown;

            PdfRevocationStatus Status(PdfSecurityStore store) => PdfRevocationChecker.Check(leaf, issuer, store);
        }
    }

    /// <summary>A status the response does not give, an unsupported hash or another issuer's list leaves the status unknown.</summary>
    [Test]
    public void UnusableEntriesGiveUnknown()
    {
        using var key = PdfTestKeys.CreateEcdsa();
        using var issuer = Authority(key);
        var renamedRequest = new CertificateRequest("CN=Renamed", key, HashAlgorithmName.SHA256);
        renamedRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        renamedRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        renamedRequest.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(renamedRequest.PublicKey, false));
        using var renamed = renamedRequest.CreateSelfSigned(PdfSigning.SigningTime.AddDays(-1), PdfSigning.SigningTime.AddYears(1));
        var time = PdfSigning.SigningTime;
        Gen.Select(Gen.Byte, Gen.OneOf(OcspTestStatus.Unknown, OcspTestStatus.Unclassed)).Sample(Check, iter: Samples, threads: 1);

        bool Check(byte serial, OcspTestStatus status)
        {
            var request = new CertificateRequest("CN=Leaf", key, HashAlgorithmName.SHA256);
            using var leaf = request.Create(issuer, time, time.AddDays(1), [1, serial]);
            var unknown = OcspResponses.Build(key, issuer, leaf, time, status, "2.16.840.1.101.3.4.2.1");
            var unhashed = OcspResponses.Build(key, issuer, leaf, time, OcspTestStatus.Good, "1.2.3");
            var lists = new CertificateRevocationListBuilder();
            lists.AddEntry(leaf, time);
            var list = lists.Build(renamed, BigInteger.One, time.AddDays(1), HashAlgorithmName.SHA256, null, time);
            return PdfRevocationChecker.Check(leaf, issuer, PdfSecurityStore.Empty with { OcspResponses = [unknown, unhashed] }) == PdfRevocationStatus.Unknown
                && PdfRevocationChecker.Check(leaf, issuer, PdfSecurityStore.Empty with { Crls = [list] }) == PdfRevocationStatus.Unknown;
        }
    }

    /// <summary>Unreadable or missing revocation information never establishes a status.</summary>
    [Test]
    public void MissingAndUnreadableDataGiveUnknown()
    {
        using var key = PdfTestKeys.CreateEcdsa();
        using var issuer = Authority(key);
        FuzzInputs.Bytes.Sample(bytes =>
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                writer.WriteEnumeratedValue(OcspStatus.TryLater);
            }

            var invalid = PdfSecurityStore.Empty with { Crls = [[0, .. bytes]], OcspResponses = [writer.Encode(), [0, .. bytes]] };
            return PdfRevocationChecker.Check(issuer, issuer, invalid) == PdfRevocationStatus.Unknown
                && PdfRevocationChecker.Check(issuer, issuer, PdfSecurityStore.Empty) == PdfRevocationStatus.Unknown;
        });
    }

    /// <summary>A delegated responder must have the OCSP signing usage, and its certificate must be available to the verifier.</summary>
    [Test]
    public void DelegatedResponsesRequireTheResponderCertificateAndUsage()
    {
        using var issuerKey = PdfTestKeys.CreateEcdsa();
        using var responderKey = PdfTestKeys.CreateEcdsa();
        using var issuer = Authority(issuerKey);
        var time = PdfSigning.SigningTime;
        var leafRequest = new CertificateRequest("CN=Subject", responderKey, HashAlgorithmName.SHA256);
        using var leaf = leafRequest.Create(issuer, time, time.AddDays(1), [1]);
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(Check, iter: Samples, threads: 1);

        bool Check(bool revoked, bool include, bool permitted, bool version)
        {
            var request = new CertificateRequest("CN=Responder", responderKey, HashAlgorithmName.SHA256);
            var usages = new OidCollection { new("1.3.6.1.5.5.7.3.2") };
            if (permitted)
            {
                _ = usages.Add(new("1.3.6.1.5.5.7.3.9"));
            }

            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(usages, false));
            using var responder = request.Create(issuer, time, time.AddDays(1), [0x02]);
            var basis = OcspResponses.Build(issuerKey, issuer, leaf, time, revoked);
            var data = ResponderData(basis, responder, version);
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                writer.WriteEncodedValue(data);
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier("1.2.840.10045.4.3.2");
                }

                writer.WriteBitString(responderKey.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
                if (include)
                {
                    using var certificates = writer.PushSequence(new(TagClass.ContextSpecific, 0, true));
                    using var sequence = writer.PushSequence();
                    writer.WriteEncodedValue(responder.RawData);
                }
            }

            var store = PdfSecurityStore.Empty with { OcspResponses = [writer.Encode()] };
            return PdfRevocationChecker.Check(leaf, issuer, store) == (include && permitted ? Expected(revoked) : PdfRevocationStatus.Unknown);
        }
    }

    /// <summary>Retains the subject identifier and status but sets the actual responder identity before signing.</summary>
    /// <param name="basis">An issuer response about the same subject.</param>
    /// <param name="responder">The responder certificate.</param>
    /// <param name="version">Whether the BER producer included the default response version.</param>
    /// <returns>The response data to sign.</returns>
    private static byte[] ResponderData(byte[] basis, X509Certificate2 responder, bool version)
    {
        var input = new AsnReader(basis, AsnEncodingRules.DER).ReadSequence().ReadSequence();
        _ = input.ReadEncodedValue();
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            if (version)
            {
                using var explicitVersion = writer.PushSequence(new(TagClass.ContextSpecific, 0, true));
                writer.WriteInteger(0);
            }

            using (writer.PushSequence(new(TagClass.ContextSpecific, 1, true)))
            {
                writer.WriteEncodedValue(responder.SubjectName.RawData);
            }

            writer.WriteEncodedValue(input.ReadEncodedValue().Span);
            writer.WriteEncodedValue(input.ReadEncodedValue().Span);
        }

        return writer.Encode();
    }

    /// <summary>Makes a test CA with a known validity period.</summary>
    /// <param name="key">The signing key.</param>
    /// <returns>The CA certificate.</returns>
    private static X509Certificate2 Authority(ECDsa key)
    {
        var request = new CertificateRequest("CN=Revocation tests", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        return request.CreateSelfSigned(PdfSigning.SigningTime.AddDays(-1), PdfSigning.SigningTime.AddYears(1));
    }

    /// <summary>Wraps a basic response in the outer protocol message.</summary>
    /// <param name="basic">The response.</param>
    /// <param name="oid">The declared response type.</param>
    /// <returns>The message.</returns>
    private static byte[] Wrap(byte[] basic, string oid)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteEnumeratedValue(OcspStatus.Successful);
            using (writer.PushSequence(new(TagClass.ContextSpecific, 0, true)))
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(oid);
                writer.WriteOctetString(basic);
            }
        }

        return writer.Encode();
    }

    /// <summary>Returns the status represented by a generated revocation flag.</summary>
    /// <param name="revoked">Whether the certificate is revoked.</param>
    /// <returns>The expected status.</returns>
    private static PdfRevocationStatus Expected(bool revoked) => revoked ? PdfRevocationStatus.Revoked : PdfRevocationStatus.NotRevoked;
}
