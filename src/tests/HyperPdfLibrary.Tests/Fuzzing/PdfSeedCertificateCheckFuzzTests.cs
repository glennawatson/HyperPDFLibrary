// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that each required certificate seed constraint is independent of the others.</summary>
public sealed class PdfSeedCertificateCheckFuzzTests
{
    /// <summary>The flags for all constraints enforced by the library.</summary>
    private const int AllFlags = PdfSeedCertificate.SubjectFlag | PdfSeedCertificate.IssuerFlag | PdfSeedCertificate.PolicyFlag
        | PdfSeedCertificate.SubjectNameFlag | PdfSeedCertificate.KeyUsageFlag;

    /// <summary>A test policy under the documentation arc.</summary>
    private const string Policy = "1.3.6.1.4.1.32473.1";

    /// <summary>The signer's common name.</summary>
    private const string CommonName = "Review";

    /// <summary>The signer's organisation in the same relative name as its common name.</summary>
    private const string Organisation = "Publishing";

    /// <summary>The object identifier of organizationName.</summary>
    private const string OrganisationOid = "2.5.4.10";

    /// <summary>Subject names compare text values; an octet string, even an empty one, is not a text attribute.</summary>
    [Test]
    public void OnlyTextAttributesSatisfyTextConstraints() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Char['a', 'z'].Array, Gen.Bool).Sample(static (octets, letters, binary) =>
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            var text = new string(letters);
            using (writer.PushSequence())
            using (writer.PushSetOf())
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(Policy);
                if (binary)
                {
                    writer.WriteOctetString(octets);
                }
                else
                {
                    writer.WriteCharacterString(UniversalTagNumber.UTF8String, text);
                }
            }

            var subject = new X500DistinguishedName(writer.Encode());
            return PdfSeedCertificateCheck.HasSubjectNames([[new(Policy, text)]], subject) == !binary
                && PdfSeedCertificateCheck.HasSubjectNames([[new(Policy, string.Empty)]], subject) == (!binary && text.Length == 0);
        });

    /// <summary>The standard abbreviated and dotted forms of each attribute identify the same subject value.</summary>
    [Test]
    public void AbbreviationsIdentifyTheExpectedAttribute() =>
        Gen.Select(
            Gen.OneOf(
                new AttributeName("CN", "2.5.4.3"),
                new("SN", "2.5.4.4"),
                new("SERIALNUMBER", "2.5.4.5"),
                new("serialNumber", "2.5.4.5"),
                new("C", "2.5.4.6"),
                new("L", "2.5.4.7"),
                new("ST", "2.5.4.8"),
                new("O", OrganisationOid),
                new("OU", "2.5.4.11"),
                new("T", "2.5.4.12"),
                new("TITLE", "2.5.4.12"),
                new("GN", "2.5.4.42"),
                new("E", "1.2.840.113549.1.9.1"),
                new("emailAddress", "1.2.840.113549.1.9.1"),
                new("DC", "0.9.2342.19200300.100.1.25")),
            Gen.Char['A', 'Z']).Sample(static (name, letter) =>
            {
                var writer = new AsnWriter(AsnEncodingRules.DER);
                var value = letter.ToString();
                using (writer.PushSequence())
                using (writer.PushSetOf())
                {
                    WriteAttribute(writer, name.Oid, value);
                }

                var subject = new X500DistinguishedName(writer.Encode());
                return PdfSeedCertificateCheck.HasSubjectNames([[new(name.Short, value)], [new(name.Oid, value)]], subject)
                    && !PdfSeedCertificateCheck.HasSubjectNames([[new(name.Short, string.Empty)]], subject);
            });

    /// <summary>A certificate matching every seed entry is accepted. A mismatch matters only when its own flag is required.</summary>
    [Test]
    public void OnlyRequiredMismatchesAreReported()
    {
        using var key = PdfTestKeys.CreateEcdsa();
        using var certificate = CreateCertificate(key, false);
        byte[] issuer = [0, 1];
        byte[][] chain = [certificate.RawData, [0], issuer];
        Gen.Select(Gen.Byte, Gen.Byte).Sample((required, mismatches) =>
        {
            var seed = new PdfSeedCertificate(
                required,
                (mismatches & PdfSeedCertificate.SubjectFlag) == 0 ? [[0], certificate.RawData] : [[0]],
                (mismatches & PdfSeedCertificate.IssuerFlag) == 0 ? [issuer] : [certificate.RawData],
                (mismatches & PdfSeedCertificate.PolicyFlag) == 0 ? [Policy] : ["1.2.3"],
                [[new("CN", CommonName), new(OrganisationOid, (mismatches & PdfSeedCertificate.SubjectNameFlag) == 0 ? Organisation : CommonName)]],
                (mismatches & PdfSeedCertificate.KeyUsageFlag) == 0 ? ["0", "10XXXXXXX"] : ["0", "11"]);
            var problems = new List<string>();
            PdfSeedCertificateCheck.Check(seed, certificate, chain, problems);
            return problems.Count == BitOperations.PopCount((uint)(AllFlags & required & mismatches));
        });
    }

    /// <summary>An empty constraint does not restrict the certificate. An incomplete policy extension cannot satisfy a policy constraint.</summary>
    [Test]
    public void IncompleteExtensionDoesNotAdvertiseItsValidPrefix()
    {
        using var key = PdfTestKeys.CreateEcdsa();
        using var certificate = CreateCertificate(key, true);
        Gen.Select(Gen.Bool, Gen.Bool).Sample((required, empty) =>
        {
            var seed = new PdfSeedCertificate(required ? AllFlags : 0, [], [], empty ? [] : [Policy], [], []);
            var problems = new List<string>();
            PdfSeedCertificateCheck.Check(seed, certificate, [], problems);
            return problems.Count == (required && !empty ? 1 : 0);
        });
    }

    /// <summary>Creates a local certificate with a multi-valued relative name and a certificate policies extension.</summary>
    /// <param name="key">The certificate's private key.</param>
    /// <param name="incomplete">Whether the final policy information is missing its identifier.</param>
    /// <returns>The self-signed certificate.</returns>
    private static X509Certificate2 CreateCertificate(ECDsa key, bool incomplete)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        using (writer.PushSetOf())
        {
            WriteAttribute(writer, "2.5.4.3", CommonName);
            WriteAttribute(writer, OrganisationOid, Organisation);
        }

        var request = new CertificateRequest(new X500DistinguishedName(writer.Encode()), key, HashAlgorithmName.SHA256);
        writer.Reset();
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(Policy);
            }

            if (incomplete)
            {
                writer.PushSequence().Dispose();
            }
        }

        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new("2.5.29.32", writer.Encode(), false));
        return request.CreateSelfSigned(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(1));
    }

    /// <summary>Writes one attribute inside a relative name.</summary>
    /// <param name="writer">The DER writer.</param>
    /// <param name="oid">The attribute identifier.</param>
    /// <param name="value">Its text.</param>
    private static void WriteAttribute(AsnWriter writer, string oid, string value)
    {
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(oid);
            writer.WriteCharacterString(UniversalTagNumber.UTF8String, value);
        }
    }

    /// <summary>A PDF seed attribute and the identifier its certificate carries.</summary>
    /// <param name="Short">The PDF key.</param>
    /// <param name="Oid">The X.500 identifier.</param>
    private sealed record AttributeName(string Short, string Oid);
}
