// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks both sides of a local RFC 3161 request and reply exchange.</summary>
public sealed class PdfTimestampRequestFuzzTests
{
    /// <summary>The number of local signatures to create.</summary>
    private const int Samples = 12;

    /// <summary>The serial number assigned to the token in each independent exchange.</summary>
    private static readonly byte[] Serial = [1];

    /// <summary>A reply must bind the certificate, message imprint and nonce requested by the caller.</summary>
    [Test]
    public void MatchingReplyReturnsSignedToken()
    {
        using var issuer = new TestTimestampAuthority(PdfSigning.SigningTime);
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).Sample(CheckReply, iter: Samples, threads: 1);

        bool CheckReply(byte[] bytes, bool match)
        {
            var hash = SHA256.HashData(bytes);
            var request = PdfTimestampRequest.Create(hash, PdfDigestMethod.Sha256);
            var der = request.Encode();
            if (!Rfc3161TimestampRequest.TryDecode(der, out var decoded, out var length) || length != der.Length
                || !decoded.RequestSignerCertificate || !CryptographicOperations.FixedTimeEquals(decoded.GetMessageHash().Span, hash) || decoded.GetNonce() is not { } nonce)
            {
                return false;
            }

            var info = new Rfc3161TimestampTokenInfo(new("1.2.3"), decoded.HashAlgorithmId, hash, Serial, PdfSigning.SigningTime, nonce: match ? nonce : (ReadOnlyMemory<byte>?)null);
            var token = Sign(info, issuer.Certificate);
            var response = new AsnWriter(AsnEncodingRules.DER);
            using (response.PushSequence())
            {
                using (response.PushSequence())
                {
                    response.WriteInteger(0);
                }

                response.WriteEncodedValue(token);
            }

            try
            {
                return CryptographicOperations.FixedTimeEquals(request.ReadResponse(response.Encode()), token) && match;
            }
            catch (CryptographicException)
            {
                return !match;
            }
        }
    }

    /// <summary>A request rejects both a legacy digest and a SHA-256 input with the wrong length.</summary>
    [Test]
    public void InputLengthAndDigestAreChecked() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (value, legacy) =>
        {
            try
            {
                _ = PdfTimestampRequest.Create(new byte[] { value }, legacy ? PdfDigestMethod.Sha1 : PdfDigestMethod.Sha256);
                return false;
            }
            catch (ArgumentException ex)
            {
                return ex.ParamName == "hash" && PdfTimestampRequest.RequestMediaType == "application/timestamp-query" && PdfTimestampRequest.ResponseMediaType == "application/timestamp-reply";
            }
        });

    /// <summary>Signs the reply and identifies the authority using its certificate digest.</summary>
    /// <param name="info">The message imprint and other timestamp fields.</param>
    /// <param name="certificate">The authority's signing certificate.</param>
    /// <returns>The timestamp token.</returns>
    private static byte[] Sign(Rfc3161TimestampTokenInfo info, X509Certificate2 certificate)
    {
        var identity = new AsnWriter(AsnEncodingRules.DER);
        using (identity.PushSequence())
        using (identity.PushSequence())
        using (identity.PushSequence())
        {
            identity.WriteOctetString(SHA256.HashData(certificate.RawDataMemory.Span));
        }

        var cms = new SignedCms(new ContentInfo(new("1.2.840.113549.1.9.16.1.4"), info.Encode()));
        var signer = new CmsSigner(certificate) { IncludeOption = X509IncludeOption.EndCertOnly };
        _ = signer.SignedAttributes.Add(new AsnEncodedData("1.2.840.113549.1.9.16.2.47", identity.Encode()));
        cms.ComputeSignature(signer, true);
        return cms.Encode();
    }
}
