// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace HyperPdfLibrary.TestAssets;

/// <summary>Builds signed basic OCSP responses (RFC 6960) for test certificates.</summary>
public static class OcspResponses
{
    /// <summary>The OID of SHA-256, which names the hash of the issuer in a response.</summary>
    private const string Sha256Oid = "2.16.840.1.101.3.4.2.1";

    /// <summary>The OID of ECDSA with SHA-256.</summary>
    private const string EcdsaSha256Oid = "1.2.840.10045.4.3.2";

    /// <summary>The tag of a responder name in a response.</summary>
    private const int ResponderNameTag = 1;

    /// <summary>The tag of the status that says a certificate is good.</summary>
    private const int GoodTag = 0;

    /// <summary>The tag of the status that says a certificate is revoked.</summary>
    private const int RevokedTag = 1;

    /// <summary>The tag of the status that says the responder does not know the certificate.</summary>
    private const int UnknownTag = 2;

    /// <summary>Builds a signed basic OCSP response that gives one certificate a status.</summary>
    /// <param name="issuerKey">The issuer's ECDSA key, which signs the response.</param>
    /// <param name="issuer">The issuing certificate.</param>
    /// <param name="subject">The certificate the response is about.</param>
    /// <param name="at">When the response was produced.</param>
    /// <param name="revoked">Whether the response says the certificate is revoked, rather than good.</param>
    /// <returns>The DER response.</returns>
    public static byte[] Build(ECDsa issuerKey, X509Certificate2 issuer, X509Certificate2 subject, DateTimeOffset at, bool revoked) =>
        Build(issuerKey, issuer, subject, at, revoked ? OcspTestStatus.Revoked : OcspTestStatus.Good, Sha256Oid);

    /// <summary>Builds a signed basic OCSP response with any status, naming any hash for the certificate identifier.</summary>
    /// <param name="issuerKey">The issuer's ECDSA key, which signs the response.</param>
    /// <param name="issuer">The issuing certificate.</param>
    /// <param name="subject">The certificate the response is about.</param>
    /// <param name="at">When the response was produced.</param>
    /// <param name="status">The status to report.</param>
    /// <param name="hashOid">The hash named in the certificate identifier; the digests are always SHA-256.</param>
    /// <returns>The DER response.</returns>
    public static byte[] Build(ECDsa issuerKey, X509Certificate2 issuer, X509Certificate2 subject, DateTimeOffset at, OcspTestStatus status, string hashOid)
    {
        ArgumentNullException.ThrowIfNull(issuerKey);
        ArgumentNullException.ThrowIfNull(issuer);
        ArgumentNullException.ThrowIfNull(subject);
        var body = ResponseData(issuer, subject, at, status, hashOid);
        var response = new AsnWriter(AsnEncodingRules.DER);
        using (response.PushSequence())
        {
            response.WriteEncodedValue(body);
            using (response.PushSequence())
            {
                response.WriteObjectIdentifier(EcdsaSha256Oid);
            }

            response.WriteBitString(issuerKey.SignData(body, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
        }

        return response.Encode();
    }

    /// <summary>Builds the signed part of a response: the responder, the time and one single response.</summary>
    /// <param name="issuer">The issuing certificate.</param>
    /// <param name="subject">The certificate the response is about.</param>
    /// <param name="at">When the response was produced.</param>
    /// <param name="status">The status to report.</param>
    /// <param name="hashOid">The hash named in the certificate identifier.</param>
    /// <returns>The DER ResponseData.</returns>
    private static byte[] ResponseData(X509Certificate2 issuer, X509Certificate2 subject, DateTimeOffset at, OcspTestStatus status, string hashOid)
    {
        var data = new AsnWriter(AsnEncodingRules.DER);
        using (data.PushSequence())
        {
            using (data.PushSequence(new Asn1Tag(TagClass.ContextSpecific, ResponderNameTag, true)))
            {
                data.WriteEncodedValue(issuer.SubjectName.RawData);
            }

            data.WriteGeneralizedTime(at);
            using (data.PushSequence())
            {
                data.WriteEncodedValue(SingleResponse(issuer, subject, at, status, hashOid));
            }
        }

        return data.Encode();
    }

    /// <summary>Builds the single response for a certificate.</summary>
    /// <param name="issuer">The issuing certificate.</param>
    /// <param name="subject">The certificate the response is about.</param>
    /// <param name="at">When the response was produced.</param>
    /// <param name="status">The status to report.</param>
    /// <param name="hashOid">The hash named in the certificate identifier.</param>
    /// <returns>The DER SingleResponse.</returns>
    private static byte[] SingleResponse(X509Certificate2 issuer, X509Certificate2 subject, DateTimeOffset at, OcspTestStatus status, string hashOid)
    {
        var single = new AsnWriter(AsnEncodingRules.DER);
        using (single.PushSequence())
        {
            using (single.PushSequence())
            {
                using (single.PushSequence())
                {
                    single.WriteObjectIdentifier(hashOid);
                    single.WriteNull();
                }

                single.WriteOctetString(SHA256.HashData(subject.IssuerName.RawData));
                single.WriteOctetString(SHA256.HashData(issuer.PublicKey.EncodedKeyValue.RawData));
                single.WriteInteger(subject.SerialNumberBytes.Span);
            }

            switch (status)
            {
                case OcspTestStatus.Revoked:
                {
                    using (single.PushSequence(new Asn1Tag(TagClass.ContextSpecific, RevokedTag, true)))
                    {
                        single.WriteGeneralizedTime(at);
                    }

                    break;
                }

                case OcspTestStatus.Unknown:
                {
                    single.WriteNull(new Asn1Tag(TagClass.ContextSpecific, UnknownTag));
                    break;
                }

                case OcspTestStatus.Unclassed:
                {
                    single.WriteNull();
                    break;
                }

                default:
                {
                    single.WriteNull(new Asn1Tag(TagClass.ContextSpecific, GoodTag));
                    break;
                }
            }

            single.WriteGeneralizedTime(at);
        }

        return single.Encode();
    }
}
