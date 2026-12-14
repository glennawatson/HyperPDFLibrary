// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks signature identifiers and certificate keys against independently signed DER structures.</summary>
public sealed class PdfAlgorithmsFuzzTests
{
    /// <summary>The SHA-256 signature identifier for RSA PKCS #1.</summary>
    private const string RsaSha256 = "1.2.840.113549.1.1.11";

    /// <summary>The SHA-256 signature identifier for ECDSA.</summary>
    private const string EcSha256 = "1.2.840.10045.4.3.2";

    /// <summary>Number of signed messages tested.</summary>
    private const int Samples = 16;

    /// <summary>The algorithm, original encoded body and matching public key are all needed to verify.</summary>
    [Test]
    public void SignedStructureBindsKeyAndBody()
    {
        using var elliptic = ShakeTestSigner.CreateEcdsaCertificate("X509 structure");
        using var ec = elliptic.GetECDsaPrivateKey()!;
        using var rsa = SignatureFixtures.Signer.GetRSAPrivateKey()!;
        var disposed = X509CertificateLoader.LoadCertificate(elliptic.RawData);
        disposed.Dispose();
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).Sample(Check, iter: Samples, threads: 1);

        bool Check(byte[] data, bool useEc)
        {
            var body = new AsnWriter(AsnEncodingRules.DER);
            body.WriteOctetString(data);
            var encoded = body.Encode();
            var signature = useEc ? ec.SignData(encoded, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence) : rsa.SignData(encoded, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            {
                writer.WriteEncodedValue(encoded);
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(useEc ? EcSha256 : RsaSha256);
                }

                writer.WriteBitString(signature);
                writer.WriteNull();
            }

            var parts = PdfSignedStructure.Read(writer.Encode());
            parts.Rest.ReadNull();
            var issuer = useEc ? elliptic : SignatureFixtures.Signer;
            return MatchesMessage(parts, encoded, data)
                && parts.IsSignedBy(issuer) && !parts.IsSignedBy(useEc ? SignatureFixtures.Signer : elliptic)
                && !parts.IsSignedBy(disposed) && !PdfAlgorithms.Verify(data, null, signature, issuer);
        }
    }

    /// <summary>Checks the signed bytes, container boundary and the OID-selected digest independently.</summary>
    /// <param name="parts">The decoded structure.</param>
    /// <param name="body">The original encoded body.</param>
    /// <param name="data">The message.</param>
    /// <returns>Whether the length and digest agree.</returns>
    private static bool MatchesMessage(in PdfSignedStructure parts, byte[] body, byte[] data)
    {
        Span<byte> hash = stackalloc byte[PdfAlgorithms.MaxHashLength];
        var length = PdfAlgorithms.Hash(CmsDigests.Sha256Oid, data, hash);
        return !parts.Rest.HasData && parts.Body.Span.SequenceEqual(body) && CryptographicOperations.FixedTimeEquals(hash[..length], SHA256.HashData(data));
    }
}
