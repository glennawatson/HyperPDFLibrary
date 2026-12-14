// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks CMS container status separately from the digest and signature decisions.</summary>
public sealed class PdfCmsVerifierFuzzTests
{
    /// <summary>The number of generated messages to wrap in a signed container.</summary>
    private const int Samples = 16;

    /// <summary>Encapsulated SHA-1 can be raw or an OCTET STRING. Other ASN.1 values are not digests.</summary>
    [Test]
    public void EncapsulatedDigestNeedsTheCorrectTagAndLength() =>
        Gen.Select(FuzzInputs.Bytes, Gen.OneOf(UniversalTagNumber.OctetString, UniversalTagNumber.BitString), Gen.Bool, Gen.Bool).Sample(CheckEncapsulated, iter: Samples);

    /// <summary>The wrapped and bare forms, a wrong tag and a wrong length are all told apart for one message.</summary>
    [Test]
    public void EveryEncapsulatedFormIsToldApart() =>
        FuzzInputs.Bytes.Sample(
            static file => CheckEncapsulated(file, UniversalTagNumber.OctetString, false, true)
                && CheckEncapsulated(file, UniversalTagNumber.BitString, false, true)
                && CheckEncapsulated(file, UniversalTagNumber.OctetString, false, false)
                && CheckEncapsulated(file, UniversalTagNumber.OctetString, true, true),
            iter: 1);

    /// <summary>Unsigned fields, invalid ranges, malformed DER and unsupported formats have distinct results.</summary>
    [Test]
    public void FailureStatusPreservesTheReason() =>
        FuzzInputs.Bytes.Sample(static file =>
        {
            byte[] der = [0x05, 0x00];
            return Verify(file, [], PdfSignatureFormat.Unknown).Status == PdfCmsStatus.Unsigned
                && Verify(file, der, PdfSignatureFormat.Unknown, PdfByteRangeStatus.Missing).Status == PdfCmsStatus.ByteRangeInvalid
                && Verify(file, [0xff], PdfSignatureFormat.Unknown).Status == PdfCmsStatus.Malformed
                && Verify(file, der, PdfSignatureFormat.X509RsaSha1).Status == PdfCmsStatus.Unsupported
                && Verify(file, der, PdfSignatureFormat.Rfc3161).Status == PdfCmsStatus.Malformed
                && Verify(file, der, PdfSignatureFormat.Pkcs7Detached).Status == PdfCmsStatus.Malformed;
        });

    /// <summary>Trusting a root is not a substitute for finding the signer in the signature or the document's store.</summary>
    [Test]
    public void StoreCanSupplyAnOmittedSigningCertificate()
    {
        // A detached signature cannot be made over nothing.
        Gen.Select(FuzzInputs.Bytes.Where(static content => content.Length > 0), Gen.Bool).Sample(Check, iter: Samples);

        static bool Check(byte[] file, bool includeSigner)
        {
            var signer = new CmsSigner(SignatureFixtures.Signer) { IncludeOption = X509IncludeOption.None };
            var cms = new SignedCms(new ContentInfo(file), true);
            cms.ComputeSignature(signer, true);
            var result = Verify(file, cms.Encode(), PdfSignatureFormat.Pkcs7Detached, storeCertificates: includeSigner ? [SignatureFixtures.Signer] : []);
            try
            {
                return includeSigner
                    ? result.Status == PdfCmsStatus.Checked && result.SignatureValid && result.DigestValid
                    : result.Status == PdfCmsStatus.MissingSigner && result.Signer is null && !result.SignatureValid;
            }
            finally
            {
                DisposeChain(result);
            }
        }
    }

    /// <summary>Checks an independently signed digest with an optional ASN.1 header.</summary>
    /// <param name="file">The signed bytes.</param>
    /// <param name="tag">The tag used for the wrapped form.</param>
    /// <param name="raw">Whether to omit the wrapper.</param>
    /// <param name="lengthMatches">Whether to advertise the SHA-1 digest length.</param>
    /// <returns>Whether verification identifies exactly the valid content forms.</returns>
    private static bool CheckEncapsulated(byte[] file, UniversalTagNumber tag, bool raw, bool lengthMatches)
    {
        var hash = Sha1Digest.Compute(file);
        var encoded = raw ? hash : [(byte)tag, (byte)(lengthMatches ? hash.Length : hash.Length - 1), .. hash];
        var cms = new SignedCms(new ContentInfo(encoded));
        cms.ComputeSignature(new(SignatureFixtures.Signer), true);
        var result = Verify(file, cms.Encode(), PdfSignatureFormat.Pkcs7Sha1);
        try
        {
            return result.Status == PdfCmsStatus.Checked && result.SignatureValid && result.DigestValid == (raw || (tag == UniversalTagNumber.OctetString && lengthMatches));
        }
        finally
        {
            result.Signer?.Dispose();
            DisposeChain(result);
        }
    }

    /// <summary>Checks a container with a range covering the supplied bytes.</summary>
    /// <param name="file">The bytes covered by the range.</param>
    /// <param name="encoded">The signature dictionary's contents.</param>
    /// <param name="format">The sub-filter.</param>
    /// <param name="status">The outcome of range checking.</param>
    /// <param name="storeCertificates">The saved certificates, if present.</param>
    /// <returns>The result of checking the container.</returns>
    private static PdfCmsResult Verify(
        byte[] file,
        byte[] encoded,
        PdfSignatureFormat format,
        PdfByteRangeStatus status = PdfByteRangeStatus.Valid,
        X509Certificate2Collection? storeCertificates = null)
    {
        var field = new PdfSignatureField(1, encoded, [0, file.Length], string.Empty, string.Empty, null);
        var details = new PdfSignatureDetails(field, "signature", format, false, default, null, null, null, string.Empty, string.Empty, string.Empty, null, []);
        var context = new CmsContext(PdfSecurityStore.Empty, storeCertificates ?? [], new() { TrustedRoots = [SignatureFixtures.Signer] });
        using var source = new MemoryPdfByteSource(file);
        return PdfCmsVerifier.Verify(details, new(status, file.Length, file.Length, 0, true), source, context);
    }

    /// <summary>Releases the independently owned chain elements.</summary>
    /// <param name="result">The checked container.</param>
    private static void DisposeChain(PdfCmsResult result)
    {
        foreach (var certificate in result.Chain?.Certificates ?? [])
        {
            certificate.Dispose();
        }
    }
}
