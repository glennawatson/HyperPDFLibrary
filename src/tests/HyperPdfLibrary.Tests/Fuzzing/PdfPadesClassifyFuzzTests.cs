// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PAdES classification of damaged, partial and legacy signatures.</summary>
public sealed class PdfPadesClassifyFuzzTests
{
    /// <summary>The first version of the signing certificate attribute.</summary>
    private const string SigningCertificateOid = "1.2.840.113549.1.9.16.2.12";

    /// <summary>The number of generated messages to sign, as each one makes a signature.</summary>
    private const int Samples = 8;

    /// <summary>A single byte that starts no DER value.</summary>
    private static readonly byte[] NotDer = [0xff];

    /// <summary>A complete DER sequence that is not a CMS container.</summary>
    private static readonly byte[] NotCms = [0x30, 0x00];

    /// <summary>A report is cryptographically valid only when the container was checked and both the digest and signature hold.</summary>
    [Test]
    public void ValidityNeedsStatusDigestAndSignature() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (checkedStatus, digest, signature) =>
        {
            var status = checkedStatus ? PdfCmsStatus.Checked : PdfCmsStatus.Malformed;
            var report = Report([], status, digest, signature, false, true, 1);
            var result = PdfPadesReader.Classify(report, [report], PdfSecurityStore.Empty);
            return result.IsCryptographicallyValid == (checkedStatus && digest && signature) && result.Level == PdfPadesLevel.None;
        });

    /// <summary>A later time stamp counts only when both ranges are valid and it closes a later revision.</summary>
    [Test]
    public void LaterTimeStampNeedsValidRanges() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Int[0, 2]).Sample(static (firstValid, stampValid, isStamp, end) =>
        {
            var first = Report([], PdfCmsStatus.Checked, true, true, false, firstValid, 1);
            var stamp = Report([], PdfCmsStatus.Checked, true, true, isStamp, stampValid, end);
            var result = PdfPadesReader.Classify(first, [first, stamp], PdfSecurityStore.Empty);
            var expected = isStamp && firstValid && stampValid && end > 1;
            return result.Findings.Single(static f => f.Rule == "TimeStamp").Passed == expected;
        });

    /// <summary>A signature that cannot be read, or has no signer, has no signed attributes.</summary>
    [Test]
    public void UnreadableSignaturesHaveNoAttributes() =>
        Gen.OneOf(
            Gen.Const(NotDer),
            Gen.Const(NotCms),
            Gen.Const(Unsigned()))
            .Sample(static contents => PdfPadesReader.ReadSignedAttributes(contents).Count == 0);

    /// <summary>The older signing certificate attribute is accepted in place of the second version.</summary>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task LegacySigningCertificateIsAccepted() =>
        FuzzInputs.Bytes.Where(static content => content.Length > 0).SampleAsync(
            static async file =>
            {
                var cms = new SignedCms(new ContentInfo(file), true);
                var signer = new CmsSigner(SignatureFixtures.Signer);
                _ = signer.SignedAttributes.Add(new AsnEncodedData(SigningCertificateOid, [0x30, 0x00]));
                cms.ComputeSignature(signer, true);
                var report = Report(cms.Encode(), PdfCmsStatus.Checked, true, true, false, true, 1);
                var result = PdfPadesReader.Classify(report, [report], PdfSecurityStore.Empty);
                await Assert.That(result.Findings.Single(static f => f.Rule == "SigningCertificate").Passed).IsTrue();
                await Assert.That(result.Findings.Single(static f => f.Rule == "ContentTypeAndDigest").Passed).IsTrue();
            },
            iter: Samples);

    /// <summary>Builds a report from the facts classification reads.</summary>
    /// <param name="contents">The signature contents.</param>
    /// <param name="status">The container status.</param>
    /// <param name="digest">Whether the digest matched.</param>
    /// <param name="signature">Whether the signature verified.</param>
    /// <param name="timestamp">Whether this is a document time stamp.</param>
    /// <param name="valid">Whether the byte range is valid.</param>
    /// <param name="signedEnd">Where the signed revision ends.</param>
    /// <returns>The report.</returns>
    private static PdfSignatureValidationReport Report(byte[] contents, PdfCmsStatus status, bool digest, bool signature, bool timestamp, bool valid, int signedEnd)
    {
        var format = timestamp ? PdfSignatureFormat.Rfc3161 : PdfSignatureFormat.CadesDetached;
        var field = new PdfSignatureField(1, contents, [], string.Empty, string.Empty, null);
        var details = new PdfSignatureDetails(field, nameof(signature), format, false, default, null, null, null, string.Empty, string.Empty, string.Empty, null, []);
        var rangeStatus = valid ? PdfByteRangeStatus.Valid : PdfByteRangeStatus.Missing;
        var cms = new PdfCmsResult(status, digest, signature, null, string.Empty, null, null, null, string.Empty);
        return new(details, new(rangeStatus, signedEnd, signedEnd, 0, false), false, [], cms);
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
}
