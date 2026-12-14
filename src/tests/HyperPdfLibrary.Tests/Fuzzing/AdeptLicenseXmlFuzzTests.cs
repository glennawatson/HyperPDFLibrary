// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Tests.Syntax;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how a signed ADEPT licence is read, and why one is refused, whichever part of it is changed.</summary>
public sealed class AdeptLicenseXmlFuzzTests
{
    /// <summary>The message of a file without the ADEPT handler.</summary>
    private const string NoEncryption = "no ADEPT encryption";

    /// <summary>The bytes of a SHA-256 certificate fingerprint.</summary>
    private const int PinLength = 32;

    /// <summary>The longest generated name.</summary>
    private const int NameLength = 8;

    /// <summary>The characters of one base64 group.</summary>
    private const int Quartet = 4;

    /// <summary>The most elements in a generated permission set.</summary>
    private const int MostElements = 4;

    /// <summary>The largest generated limit of a condition.</summary>
    private const int MaximumCount = 999;

    /// <summary>The permission sets sampled, each signed for real.</summary>
    private const int GrantSamples = 300;

    /// <summary>The error of an absent licence.</summary>
    private const string Missing = "missing or malformed";

    /// <summary>The error of a licence that cannot be read.</summary>
    private const string Malformed = "is malformed";

    /// <summary>A block type other than one.</summary>
    private const byte OtherType = 2;

    /// <summary>The object number of the encryption dictionary.</summary>
    private const int EncryptionObject = 2;

    /// <summary>The number of licences sampled.</summary>
    private const int Samples = 4;

    /// <summary>The bits of the signing key.</summary>
    private const int KeyBits = 2048;

    /// <summary>The bytes of a SHA-1 digest.</summary>
    private const int DigestLength = 20;

    /// <summary>A digest so long that fewer than eight padding bytes are left.</summary>
    private const int CrowdingDigestLength = 250;

    /// <summary>More levels of XML than are read.</summary>
    private const int TooDeep = 40;

    /// <summary>The length of a field too long for its two-byte length.</summary>
    private const int TooLong = 70_000;

    /// <summary>A licence field longer than the largest read.</summary>
    private const int OversizedLicense = 4_194_308;

    /// <summary>The namespace of a licence.</summary>
    private const string Namespace = "http://ns.adobe.com/adept";

    /// <summary>The issuer of the supported profile.</summary>
    private const string Issuer = "https://nasigningservice.adobe.com/licensesign";

    /// <summary>The permissions of the template.</summary>
    private const string Permissions = "<permissions><display/><excerpt/><print/></permissions>";

    /// <summary>The account of the template.</summary>
    private const string AccountElement = "<user>urn:uuid:7b5be0c1-9a0f-4f57-9a5b-0b6f4a9b6c11</user>";

    /// <summary>The publication of the template.</summary>
    private const string Resource = "<resource>urn:uuid:3f1e9d2a-55a4-4c0b-8f0e-6d4b2c1a0e22</resource>";

    /// <summary>The error of a licence with a part missing.</summary>
    private const string Incomplete = "incomplete or uses";

    /// <summary>The error of a repeated field.</summary>
    private const string Repeated = "repeats a scalar";

    /// <summary>The error of a bad identifier.</summary>
    private const string BadIdentifier = "identifier is invalid";

    /// <summary>The start of the service record.</summary>
    private const string Service = "<licenseServiceInfo>";

    /// <summary>The start of the signed token.</summary>
    private const string Token = $"<licenseToken xmlns=\"{Namespace}\">";

    /// <summary>The publication the template names.</summary>
    private static readonly Guid Publication = new("3f1e9d2a-55a4-4c0b-8f0e-6d4b2c1a0e22");

    /// <summary>The signer's key.</summary>
    private static readonly RSA Key = PdfTestKeys.CreateRsa(KeyBits);

    /// <summary>The signer's certificate.</summary>
    private static readonly X509Certificate2 Certificate = CreateCertificate();

    /// <summary>The fingerprint of the certificate.</summary>
    private static readonly string Pin = Certificate.GetCertHashString(HashAlgorithmName.SHA256);

    /// <summary>What a permission set can hold.</summary>
    private enum PermissionElement
    {
        /// <summary>A plain display grant.</summary>
        Display = 0,

        /// <summary>A display grant with a condition.</summary>
        ConditionalDisplay = 1,

        /// <summary>A display element of another namespace.</summary>
        ForeignDisplay = 2,

        /// <summary>An excerpt rule.</summary>
        Excerpt = 3,

        /// <summary>A print rule.</summary>
        Print = 4,

        /// <summary>A rule the reader does not report.</summary>
        Other = 5,
    }

    /// <summary>Gets the case that changes nothing.</summary>
    private static AdeptRightsCase Unchanged => new(null, static text => text, static text => text);

    /// <summary>Every change to a signed licence is read, or refused with its own reason.</summary>
    [Test]
    public void ReportsEveryDefect() =>
        Gen.Byte.Sample(
            static note =>
            {
                foreach (var (name, change) in Cases(note).Select(static (change, index) => (index, change)))
                {
                    var error = Read(Build(change), Pin);
                    if (change.Error is null ? error is not null : error?.Contains(change.Error, StringComparison.Ordinal) != true)
                    {
                        throw new InvalidOperationException($"Case {name} gave {error ?? "no error"}, expected {change.Error ?? "no error"}");
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>What the signed permissions grant is reported as written.</summary>
    [Test]
    public void ReportsWhatThePermissionsGrant() =>
        Gen.Select(Gen.Enum<PermissionElement>().Array[0, MostElements], Gen.Bool, Gen.Int[1, MaximumCount]).Sample(
            static (elements, limited, count) =>
            {
                var body = string.Concat(elements.Select(element => ElementText(element, count)));
                var attribute = limited ? $" until=\"{count}\"" : string.Empty;
                var permissions = body.Length == 0 ? $"<permissions{attribute}/>" : $"<permissions{attribute}>{body}</permissions>";
                var displays = elements.Count(static element => element is PermissionElement.Display or PermissionElement.ConditionalDisplay);
                var plain = displays == 1 && !limited && !elements.Contains(PermissionElement.ConditionalDisplay);
                return Grants(permissions) == $"{plain} {elements.Contains(PermissionElement.Excerpt)} {elements.Contains(PermissionElement.Print)}";
            },
            iter: GrantSamples);

    /// <summary>A licence signed by another key, or by a certificate without an RSA key, is refused.</summary>
    [Test]
    public void RefusesOtherSigners() =>
        Gen.Select(Gen.Byte.Array[PinLength], Gen.Bool).Sample(
            static (other, larger) =>
            {
                using var elliptic = RecipientCertificates.EllipticCurve(larger ? ECCurve.NamedCurves.nistP384 : ECCurve.NamedCurves.nistP256);
                var rights = Build(Unchanged);
                var swapped = rights.Replace(Convert.ToBase64String(Certificate.RawData), Convert.ToBase64String(elliptic.RawData), StringComparison.Ordinal);
                return Read(rights, Convert.ToHexString(other))!.Contains("untrusted", StringComparison.Ordinal)
                    && Read(swapped, elliptic.GetCertHashString(HashAlgorithmName.SHA256))!.Contains("signature is invalid", StringComparison.Ordinal);
            },
            iter: Samples);

    /// <summary>Only a whole type-1 block over the digest verifies.</summary>
    [Test]
    public void VerifiesOnlyAWholeBlock() =>
        Gen.Byte.Array[DigestLength].Sample(
            static digest =>
            {
                var block = AdeptLicenseFixture.Block(Key, digest);
                var modulus = Key.ExportParameters(false).Modulus!;
                var separator = block.Length - DigestLength - 1;
                var crowded = new byte[CrowdingDigestLength];
                return Verifies(digest, block)
                    && !AdeptLicenseSignature.Verify(Key, digest, new byte[block.Length - 1])
                    && !AdeptLicenseSignature.Verify(Key, digest, modulus)
                    && !Verifies(digest, With(block, 0, 1))
                    && !Verifies(digest, With(block, 1, OtherType))
                    && !Verifies(digest, With(block, separator, 1))
                    && !Verifies(digest, With(block, separator - 1, 0))
                    && !Verifies(digest, With(block, separator + 1, (byte)(digest[0] ^ 1)))
                    && !Verifies(crowded, AdeptLicenseFixture.Block(Key, crowded));
            },
            iter: Samples);

    /// <summary>A PDF without a usable licence says why.</summary>
    [Test]
    public void RefusesEveryUnusableFile() =>
        Gen.Select(Gen.Char['a', 'z'].Array[1, NameLength], Gen.Int[1, NameLength], Gen.Byte.Array[PinLength]).Sample(
            static (letters, groups, other) =>
            {
                const string book = "/Filter /EBX_HANDLER /EBX_BOOKID (urn:uuid:3f1e9d2a-55a4-4c0b-8f0e-6d4b2c1a0e22)";
                var rights = Build(Unchanged);
                var certificate = Convert.ToBase64String(Certificate.RawData);
                var junk = new string(letters);
                (string Encrypt, string Error)[] files =
                [
                    ($"/Filter /X{junk}", NoEncryption),
                    ($"/Filter /EBX_HANDLER /EBX_BOOKID ({junk})", BadIdentifier),
                    (book, Missing),
                    ($"{book} /ADEPT_LICENSE ()", Missing),
                    ($"{book} /ADEPT_LICENSE ({junk}!)", Missing),
                    ($"{book} /ADEPT_LICENSE ({new string('A', OversizedLicense + (groups * Quartet))})", Missing),
                    ($"{book} /ADEPT_LICENSE ({new string('/', groups * Quartet)})", Malformed),
                    ($"{book} /ADEPT_LICENSE ({Compress($"<{junk}")})", Malformed),
                    ($"{book} /ADEPT_LICENSE ({Compress(rights.Replace(certificate, "!", StringComparison.Ordinal))})", Malformed),
                    ($"{book} /ADEPT_LICENSE ({Compress(rights)})", "untrusted"),
                ];
                var wrongPin = Convert.ToHexString(other);
                return Array.TrueForAll(files, file => OpenError(file.Encrypt, wrongPin)!.Contains(file.Error, StringComparison.Ordinal))
                    && OpenError(null, wrongPin)!.Contains(NoEncryption, StringComparison.Ordinal);
            },
            iter: 1 + 1);

    /// <summary>A licence that names a trusted fingerprint whose bytes are no certificate is malformed.</summary>
    [Test]
    public void RefusesBytesThatAreNoCertificate() =>
        Gen.Byte.Array[DigestLength].Sample(
            static bytes =>
            {
                const string book = "/Filter /EBX_HANDLER /EBX_BOOKID (urn:uuid:3f1e9d2a-55a4-4c0b-8f0e-6d4b2c1a0e22)";
                var rights = Build(Unchanged)
                    .Replace(Convert.ToBase64String(Certificate.RawData), Convert.ToBase64String(bytes), StringComparison.Ordinal);
                return OpenError($"{book} /ADEPT_LICENSE ({Compress(rights)})", Convert.ToHexString(SHA256.HashData(bytes)))!
                    .Contains(Malformed, StringComparison.Ordinal);
            },
            iter: Samples);

    /// <summary>Writes one element of a permission set.</summary>
    /// <param name="element">The element.</param>
    /// <param name="count">The limit a condition names.</param>
    /// <returns>The XML.</returns>
    private static string ElementText(PermissionElement element, int count) => element switch
    {
        PermissionElement.Display => "<display/>",
        PermissionElement.ConditionalDisplay => $"<display><until>{count}</until></display>",
        PermissionElement.ForeignDisplay => "<display xmlns=\"urn:other\"/>",
        PermissionElement.Excerpt => "<excerpt/>",
        PermissionElement.Print => "<print/>",
        _ => $"<play count=\"{count}\"/>",
    };

    /// <summary>Lists the changes to a signed licence.</summary>
    /// <param name="note">A value for unknown fields.</param>
    /// <returns>The cases.</returns>
    private static IEnumerable<AdeptRightsCase> Cases(byte note)
    {
        AdeptRightsCase[][] groups = [ReadableCases(note), StructureCases(), IncompleteCases(), IdentifierCases(), LimitCases()];
        return groups.SelectMany(static group => group);
    }

    /// <summary>Lists changes that leave the licence readable.</summary>
    /// <param name="note">A value for unknown fields.</param>
    /// <returns>The cases.</returns>
    private static AdeptRightsCase[] ReadableCases(byte note) =>
    [
        AdeptRightsCase.Signed(null, AccountElement, AccountElement),
        AdeptRightsCase.Signed(null, AccountElement, $"<other xmlns=\"urn:x\" xmlns:q=\"urn:q\" q:c=\"3\" b=\"{note}\" a=\"1\"><![CDATA[{note}]]>t<child/></other>{AccountElement}"),
        AdeptRightsCase.Signed(null, AccountElement, $"<empty/><note a=\"{note}\"/>{AccountElement}"),
        AdeptRightsCase.Signed(null, AccountElement, $"<!-- {note} --><blank> </blank>{AccountElement}"),
        AdeptRightsCase.Changed(null, Service, $"{Service}<other>{note}</other>"),
        AdeptRightsCase.Changed(null, Token, $"<other>{note}</other>{Token}"),
    ];

    /// <summary>Lists changes to the shape of the document.</summary>
    /// <returns>The cases.</returns>
    private static AdeptRightsCase[] StructureCases() =>
    [
        new("rights document is missing", static text => text, static _ => "<other/>"),
        new("rights document is missing", static text => text, static _ => $"<rights xmlns=\"{Namespace}\"/>"),
        AdeptRightsCase.Changed("non-empty ADEPT licence token", Token, $"<licenseToken/>{Token}"),
        AdeptRightsCase.Changed("non-empty ADEPT licence token", "</licenseToken>", $"</licenseToken>{Token}</licenseToken>"),
        AdeptRightsCase.Changed("licence service record", Service, $"<licenseServiceInfo/>{Service}"),
        AdeptRightsCase.Changed("licence service record", Service, $"{Service}</licenseServiceInfo>{Service}"),
        AdeptRightsCase.Changed(Repeated, AccountElement, AccountElement + AccountElement),
        AdeptRightsCase.Changed(Repeated, Service, $"{Service}<certificate>a</certificate>"),
        AdeptRightsCase.Changed(Repeated, Service, $"{Service}<licenseURL>a</licenseURL>"),
        AdeptRightsCase.Changed("repeats its permissions", Permissions, Permissions + Permissions),
        AdeptRightsCase.Changed("signature is invalid", "<print/>", string.Empty),
    ];

    /// <summary>Lists changes that leave a required part out.</summary>
    /// <returns>The cases.</returns>
    private static AdeptRightsCase[] IncompleteCases() =>
    [
        new(Incomplete, static text => text, static _ => $"<rights xmlns=\"{Namespace}\"><other/></rights>"),
        AdeptRightsCase.Changed(Incomplete, "signature>", "unsigned>"),
        AdeptRightsCase.Changed(Incomplete, Permissions, string.Empty),
        AdeptRightsCase.Signed(Incomplete, Issuer, "https://example.invalid/"),
        AdeptRightsCase.Changed(Incomplete, $"{Service}<licenseURL>{Issuer}", $"{Service}<licenseURL>other"),
        AdeptRightsCase.Changed(Incomplete, "certificate>", "other>"),
    ];

    /// <summary>Lists changes to the identifiers.</summary>
    /// <returns>The cases.</returns>
    private static AdeptRightsCase[] IdentifierCases() =>
    [
        AdeptRightsCase.Signed(BadIdentifier, AccountElement, string.Empty),
        AdeptRightsCase.Signed(BadIdentifier, AccountElement, "<user> </user>"),
        AdeptRightsCase.Signed(BadIdentifier, AccountElement, "<user>someone</user>"),
        AdeptRightsCase.Signed(BadIdentifier, AccountElement, "<user>urn:uuid:someone</user>"),
        AdeptRightsCase.Signed(BadIdentifier, AccountElement, $"<user>urn:uuid:{Guid.Empty:D}</user>"),
        AdeptRightsCase.Signed("different PDF publication", Resource, "<resource>urn:uuid:7b5be0c1-9a0f-4f57-9a5b-0b6f4a9b6c11</resource>"),
    ];

    /// <summary>Lists changes past the limits.</summary>
    /// <returns>The cases.</returns>
    private static AdeptRightsCase[] LimitCases()
    {
        var deep = string.Concat(Enumerable.Repeat("<d>", TooDeep)) + string.Concat(Enumerable.Repeat("</d>", TooDeep));
        return
        [
            AdeptRightsCase.Changed("too many levels", AccountElement, deep + AccountElement),
            AdeptRightsCase.Changed("length limit", AccountElement, $"<big>{new string('x', TooLong)}</big>{AccountElement}"),
        ];
    }

    /// <summary>Builds a licence with a change, signing the token after the first part of it.</summary>
    /// <param name="change">The change.</param>
    /// <returns>The licence XML.</returns>
    private static string Build(AdeptRightsCase change)
    {
        var token = change.Token($"{Token}{AccountElement}{Resource}<licenseURL>{Issuer}</licenseURL>{Permissions}</licenseToken>");
        var signature = Convert.ToBase64String(AdeptLicenseFixture.Sign(Key, token));
        var signed = token.Replace("</licenseToken>", $"<signature>{signature}</signature></licenseToken>", StringComparison.Ordinal);
        var service = $"{Service}<licenseURL>{Issuer}</licenseURL><certificate>{Convert.ToBase64String(Certificate.RawData)}</certificate></licenseServiceInfo>";
        return change.Rights($"<rights xmlns=\"{Namespace}\">{signed}{service}</rights>");
    }

    /// <summary>Reads a licence.</summary>
    /// <param name="rights">The XML.</param>
    /// <param name="pin">The trusted fingerprint.</param>
    /// <returns>The error, or <see langword="null"/> when it is read.</returns>
    private static string? Read(string rights, string pin)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(rights));
        try
        {
            _ = AdeptLicenseXml.Read(stream, Publication, pin, CancellationToken.None);
            return null;
        }
        catch (PdfException exception)
        {
            return exception.Message;
        }
    }

    /// <summary>Gets what a licence with these permissions grants.</summary>
    /// <param name="permissions">The permissions element.</param>
    /// <returns>Plain display, excerpt and print.</returns>
    private static string Grants(string permissions)
    {
        var change = AdeptRightsCase.Signed(null, Permissions, permissions);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Build(change)));
        var license = AdeptLicenseXml.Read(stream, Publication, Pin, CancellationToken.None);
        return $"{license.HasPlainDisplayGrant} {license.HasExcerptRule} {license.HasPrintRule}";
    }

    /// <summary>Determines whether a block, signed with the key, verifies over a digest.</summary>
    /// <param name="digest">The digest.</param>
    /// <param name="block">The block.</param>
    /// <returns>Whether it verifies.</returns>
    private static bool Verifies(byte[] digest, byte[] block) => AdeptLicenseSignature.Verify(Key, digest, AdeptLicenseFixture.SignBlock(Key, block));

    /// <summary>Copies a block with one byte changed.</summary>
    /// <param name="block">The block.</param>
    /// <param name="index">The byte to change.</param>
    /// <param name="value">Its value.</param>
    /// <returns>The copy.</returns>
    private static byte[] With(byte[] block, int index, byte value)
    {
        var copy = block.ToArray();
        copy[index] = value;
        return copy;
    }

    /// <summary>Compresses and encodes licence XML as a PDF holds it.</summary>
    /// <param name="rights">The XML.</param>
    /// <returns>The base64 text.</returns>
    private static string Compress(string rights)
    {
        using var compressed = new MemoryStream();
        using (var deflate = new DeflateStream(compressed, CompressionMode.Compress, leaveOpen: true))
        {
            deflate.Write(Encoding.UTF8.GetBytes(rights));
        }

        return Convert.ToBase64String(compressed.ToArray());
    }

    /// <summary>Reads the licence of a file.</summary>
    /// <param name="encrypt">The entries of the encryption dictionary, or <see langword="null"/> for a file without one.</param>
    /// <param name="pin">The trusted fingerprint.</param>
    /// <returns>The error, or <see langword="null"/> when it is read.</returns>
    private static string? OpenError(string? encrypt, string pin)
    {
        var pdf = new RawPdf().Object(1, "<< /Type /Catalog >>").Object(EncryptionObject, $"<< {encrypt} >>");
        var file = pdf.Table(EncryptionObject + 1, encrypt is null ? "/Root 1 0 R" : "/Root 1 0 R /Encrypt 2 0 R").ToArray();
        using var source = new MemoryPdfByteSource(file);
        try
        {
            _ = PdfAdeptLicense.Read(source, pin, CancellationToken.None);
            return null;
        }
        catch (PdfException exception)
        {
            return exception.Message;
        }
    }

    /// <summary>Makes the signer's certificate.</summary>
    /// <returns>The certificate.</returns>
    private static X509Certificate2 CreateCertificate()
    {
        var request = new CertificateRequest("CN=ADEPT test issuer", Key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1));
    }
}
