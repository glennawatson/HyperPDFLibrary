// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks recipient classification and identifiers against certificates with independently selected extensions.</summary>
public sealed class CmsRecipientKindsFuzzTests
{
    /// <summary>The number of temporary certificates to sample.</summary>
    private const int Samples = 24;

    /// <summary>Transport requires encipherment and agreement requires key agreement, unless the certificate imposes no restriction.</summary>
    [Test]
    public void KeyUsageRestrictsEachRecipientType()
    {
        using var rsa = RSA.Create();
        using var ec = PdfTestKeys.CreateEcdsa();
        var issuer = new X500DistinguishedName("CN=Recipient issuer");
        var signer = X509SignatureGenerator.CreateForRSA(rsa, RSASignaturePadding.Pkcs1);
        var time = PdfSigning.SigningTime;
        Gen.Select(Gen.Bool, Gen.Bool, Gen.OneOf(X509KeyUsageFlags.KeyAgreement, X509KeyUsageFlags.DataEncipherment, X509KeyUsageFlags.KeyEncipherment, X509KeyUsageFlags.DigitalSignature)).Sample(
            (elliptic, restrict, usage) =>
            {
                var request = elliptic
                    ? new CertificateRequest("CN=Recipient", ec, HashAlgorithmName.SHA256)
                    : new CertificateRequest("CN=Recipient", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
                if (restrict)
                {
                    request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, true));
                }

                using var cert = request.Create(issuer, signer, time, time.AddDays(1), [1]);
                var permitted = elliptic ? usage == X509KeyUsageFlags.KeyAgreement : usage is X509KeyUsageFlags.DataEncipherment or X509KeyUsageFlags.KeyEncipherment;
                var kind = elliptic ? CmsRecipientKind.EllipticCurve : CmsRecipientKind.Rsa;
                return CmsRecipientKinds.Classify(cert) == (!restrict || permitted ? kind : CmsRecipientKind.Unsupported);
            },
            iter: Samples,
            threads: 1);
    }

    /// <summary>Explicit subject key identifiers override the default SHA-1 of the public key bits; issuer and serial must both match.</summary>
    [Test]
    public void RecipientIdentifiersMatchTheCertificate()
    {
        using var key = PdfTestKeys.CreateEcdsa();
        Gen.Select(Gen.Byte.Array[1, Samples], Gen.Bool).Sample(
            (identifier, include) =>
            {
                var request = new CertificateRequest("CN=Named recipient", key, HashAlgorithmName.SHA256);
                if (include)
                {
                    request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(identifier, false));
                }

                using var cert = request.CreateSelfSigned(PdfSigning.SigningTime, PdfSigning.SigningTime.AddDays(1));
                var identity = CmsRecipientMatching.Identify(cert);
                var expected = include ? identifier : new X509SubjectKeyIdentifierExtension(request.PublicKey, false).SubjectKeyIdentifierBytes.ToArray();
                var writer = new AsnWriter(AsnEncodingRules.DER);
                writer.WriteEncodedValue(cert.IssuerName.RawData);
                writer.WriteInteger(cert.SerialNumberBytes.Span);
                var encoded = writer.Encode();
                return CmsRecipientMatching.SubjectKeyMatches(expected, identity) && !CmsRecipientMatching.SubjectKeyMatches([], identity)
                    && CmsRecipientMatching.IssuerAndSerialMatches(encoded, identity)
                    && !CmsRecipientMatching.IssuerAndSerialMatches(encoded, identity with { SerialNumber = ReadOnlyMemory<byte>.Empty })
                    && !CmsRecipientMatching.IssuerAndSerialMatches(encoded, identity with { Issuer = ReadOnlyMemory<byte>.Empty });
            },
            iter: Samples,
            threads: 1);
    }
}
