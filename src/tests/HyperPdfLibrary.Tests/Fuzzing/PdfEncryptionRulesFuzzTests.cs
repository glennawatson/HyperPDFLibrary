// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Tests.Signing;
using HyperPdfLibrary.Tests.Syntax;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which requests to encrypt a file are refused, and who may change a protected one.</summary>
public sealed class PdfEncryptionRulesFuzzTests
{
    /// <summary>Permissions that refuse most things.</summary>
    private const int Restricted = -3904;

    /// <summary>The bits of /P that the standard sets in every file.</summary>
    private const int ReservedPermissions = unchecked((int)0xFFFFF0C0);

    /// <summary>The samples of a property that builds whole files.</summary>
    private const int StructureSamples = 12;

    /// <summary>The longest generated password.</summary>
    private const int PasswordLength = 6;

    /// <summary>The PDF/A parts a file can claim.</summary>
    private const int PdfAParts = 4;

    /// <summary>The PDF/UA parts a file can claim.</summary>
    private const int PdfUaParts = 2;

    /// <summary>The permission sets beyond everything and nothing, one bit each.</summary>
    private const int RestrictedChoices = 9;

    /// <summary>The document information's object number.</summary>
    private const int MetadataObject = 2;

    /// <summary>The number of objects of a claiming file.</summary>
    private const int ClaimSize = 3;

    /// <summary>The owner password of the options.</summary>
    private const string Keeper = "keeper";

    /// <summary>The trailer entries of the files.</summary>
    private const string RootEntry = "/Root 1 0 R";

    /// <summary>A recipient's certificate.</summary>
    private static readonly X509Certificate2 Recipient = RecipientCertificates.Rsa();

    /// <summary>A plain document.</summary>
    private static readonly byte[] PlainFile = new RawPdf().Object(1, "<< /Type /Catalog >>").Table(MetadataObject, RootEntry).ToArray();

    /// <summary>A page signed once, used where only the presence of a signature matters.</summary>
    private static readonly Lazy<byte[]> SignedFile = new(static () => SigningFixtures.Sign(PlainPage(), SigningFixtures.SecondSigner, new()));

    /// <summary>The recipient lists a request may carry.</summary>
    private enum RecipientList
    {
        /// <summary>A password-encrypted file.</summary>
        Absent = 0,

        /// <summary>A list without recipients.</summary>
        Empty = 1,

        /// <summary>One usable recipient.</summary>
        One = 2,

        /// <summary>A missing recipient.</summary>
        Missing = 3,

        /// <summary>A recipient without a certificate.</summary>
        NoCertificate = 4,
    }

    /// <summary>Gets the algorithms, including values the library does not write.</summary>
    private static Gen<PdfEncryptionAlgorithm> Algorithm =>
        Gen.OneOf(Gen.Enum<PdfEncryptionAlgorithm>(), Gen.Int[PdfAParts, int.MaxValue].Select(static value => (PdfEncryptionAlgorithm)value));

    /// <summary>Gets passwords that are sometimes absent, empty or equal to each other.</summary>
    private static Gen<string?> PasswordText =>
        Gen.OneOf(
            Gen.Const((string?)null),
            Gen.Const((string?)string.Empty),
            Gen.Const((string?)Keeper),
            Gen.Char.AlphaNumeric.Array[1, PasswordLength].Select(static text => (string?)new string(text)));

    /// <summary>Gets permission sets that allow everything, nothing or one thing.</summary>
    private static Gen<PdfAccessPermissions> Permission =>
        Gen.Int[0, RestrictedChoices].Select(static choice => choice switch
        {
            0 => PdfAccessPermissions.All,
            1 => PdfAccessPermissions.None,
            _ => (PdfAccessPermissions)(1 << choice),
        });

    /// <summary>Gets options for a password-encrypted file that allows everything.</summary>
    private static PdfEncryptionOptions Passwords => new() { UserPassword = "reader", OwnerPassword = Keeper };

    /// <summary>Options are refused exactly when the algorithm, the recipients or the passwords make them unusable.</summary>
    [Test]
    public void RefusesUnusableOptions() =>
        Gen.Select(Algorithm, Gen.Enum<RecipientList>(), PasswordText, PasswordText, Permission).Sample(
            static (algorithm, list, user, owner, permissions) =>
            {
                var options = new PdfEncryptionOptions { Algorithm = algorithm, Recipients = RecipientsFor(list, permissions), UserPassword = user, OwnerPassword = owner, Permissions = permissions };
                var unusablePasswords = permissions != PdfAccessPermissions.All && (string.IsNullOrEmpty(owner) || owner == user);
                var unusableRecipients = list != RecipientList.One || !string.IsNullOrEmpty(user) || !string.IsNullOrEmpty(owner) || algorithm == PdfEncryptionAlgorithm.Aes256Gcm;
                var expected = !Enum.IsDefined(algorithm) || (algorithm == PdfEncryptionAlgorithm.Aes256Gcm && !AesGcm.IsSupported)
                    || (list == RecipientList.Absent ? unusablePasswords : unusableRecipients);
                return Error(() => PdfEncryptionRules.CheckOptions(options)) is not null == expected;
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>AES-GCM is refused only where the computer has no such cipher.</summary>
    [Test]
    public void NeedsTheCipherOfTheAlgorithm() =>
        Gen.Select(Gen.Enum<PdfEncryptionAlgorithm>(), Gen.Bool).Sample(static (algorithm, supported) =>
            (Error(() => PdfEncryptionRules.CheckCipherAvailable(algorithm, supported)) is PdfException)
                == (algorithm == PdfEncryptionAlgorithm.Aes256Gcm && !supported));

    /// <summary>A save that would break a signature, a claim or someone's authority is refused.</summary>
    [Test]
    public void RefusesProtectionThatWouldBreakTheFile() =>
        Gen.Select(Gen.Int[1, PdfAParts], Gen.Int[1, PdfUaParts], PasswordText, Gen.Bool).Sample(
            static (part, accessiblePart, owner, aes128) =>
            {
                var conformance = part < PdfAParts ? "<pdfaid:conformance>B</pdfaid:conformance>" : "<pdfaid:rev>2020</pdfaid:rev>";
                var archive = Claiming($"<pdfaid:part>{part}</pdfaid:part>{conformance}");
                var accessible = Claiming($"<pdfuaid:part>{accessiblePart}</pdfuaid:part>");
                var algorithm = aes128 ? PdfEncryptionAlgorithm.Aes128 : PdfEncryptionAlgorithm.Aes256;
                var keeper = Keeper + owner;
                var narrow = Owned(algorithm, keeper, PdfAccessPermissions.None);
                var readable = Owned(algorithm, keeper, PdfAccessPermissions.ExtractForAccessibility);
                var locked = accessiblePart == 1 && aes128;
                return Check(PlainFile, default, narrow) is null
                    && Check(PlainFile, new(false, true), narrow) is ArgumentException
                    && Check(SignedFile.Value, default, narrow) is PdfException
                    && Check(archive, default, narrow) is PdfException
                    && (Check(accessible, default, narrow) is PdfException { Error: PdfError.ClaimUnmet }) == locked
                    && Check(accessible, default, readable) is null
                    && Check(accessible, default, new() { Algorithm = algorithm, Recipients = [new(Recipient, PdfAccessPermissions.All)] }) is null;
            },
            iter: StructureSamples);

    /// <summary>Only the owner, or a file that allows everything, may have its protection changed.</summary>
    [Test]
    public void ChangingProtectionNeedsTheOwner() =>
        Gen.Int.Sample(
            static bits =>
            {
                foreach (var permissions in new[] { bits | ReservedPermissions, MacProtection.MacNotRequired })
                {
                    var file = MacPdf.Create(MacProtection.Standard(false, permissions), MacToken.Sha256, false);
                    var free = PdfPermissionBits.AllowsEverything(permissions);
                    if (Check(file, default, Passwords, AesGcmPdf.UserPassword) is PdfException == free
                        || Check(file, new() { OwnerVerified = true }, Passwords, AesGcmPdf.UserPassword) is not null
                        || Check(file, default, Passwords, AesGcmPdf.OwnerPassword) is not null)
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: StructureSamples);

    /// <summary>A protected document tells what it uses and who may change it.</summary>
    [Test]
    public void DescribesAndAuthorises() =>
        Gen.Select(Gen.Int, Gen.Int, Gen.Char.AlphaNumeric.Array[1, PasswordLength]).Sample(
            static (userBits, recipientBits, guess) =>
            {
                var permissions = userBits | ReservedPermissions;
                using var user = PdfDocumentReader.Open(MacPdf.Create(MacProtection.Standard(false, permissions), MacToken.Sha256, false), AesGcmPdf.UserPassword);
                using var plain = PdfDocumentReader.Open(PlainFile, string.Empty);
                var described = PdfProtectionAuthority.Describe(user);
                var free = PdfPermissionBits.AllowsEverything(permissions);
                var wrong = $"wrong {new string(guess)}";
                return described is { IsPublicKey: false, Algorithm: PdfEncryptionAlgorithm.Aes256 } && described.CanChange == free
                    && PdfProtectionAuthority.Describe(plain).CanChange && PdfProtectionAuthority.IsAuthorised(plain, wrong)
                    && PdfProtectionAuthority.IsAuthorised(user, null) == free
                    && PdfProtectionAuthority.IsAuthorised(user, wrong) == free
                    && PdfProtectionAuthority.IsAuthorised(user, AesGcmPdf.UserPassword) == free
                    && PdfProtectionAuthority.IsAuthorised(user, AesGcmPdf.OwnerPassword)
                    && PublicKeyAuthorityFollowsTheRecipient(recipientBits, wrong);
            },
            iter: StructureSamples);

    /// <summary>The owner of a file without an identifier is still recognised.</summary>
    [Test]
    public void AuthorisesTheOwnerOfAFileWithoutAnIdentifier() =>
        Gen.Select(Gen.Char.AlphaNumeric.Array[1, PasswordLength], Gen.Bool).Sample(
            static (guess, right) =>
            {
                var encrypt = MacProtection.Standard(false, Restricted).EncryptText;
                var file = new RawPdf().Object(1, "<< /Type /Catalog >>").Table(MetadataObject, $"{RootEntry} /Encrypt {encrypt}").ToArray();
                using var document = PdfDocumentReader.Open(file, AesGcmPdf.UserPassword);
                var password = right ? AesGcmPdf.OwnerPassword : $"wrong {new string(guess)}";
                return PdfProtectionAuthority.IsAuthorised(document, password) == right;
            },
            iter: StructureSamples);

    /// <summary>A refused result throws its reason, and a written one returns itself.</summary>
    [Test]
    public void ThrowsOnlyWhenRefused() =>
        Gen.String.Sample(static reason =>
        {
            var written = new PdfProtectionResult(null, []);
            var refused = new PdfProtectionResult(reason, []);
            return written.Written && ReferenceEquals(written.ThrowIfRefused(), written)
                && !refused.Written && Error(() => _ = refused.ThrowIfRefused()) is PdfException;
        });

    /// <summary>Gets options with an owner password and a permission set.</summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="owner">The owner password.</param>
    /// <param name="permissions">The permissions.</param>
    /// <returns>The options.</returns>
    private static PdfEncryptionOptions Owned(PdfEncryptionAlgorithm algorithm, string owner, PdfAccessPermissions permissions) =>
        new() { Algorithm = algorithm, OwnerPassword = owner, Permissions = permissions };

    /// <summary>Builds the recipients of a list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="permissions">The recipient's permissions.</param>
    /// <returns>The recipients, or <see langword="null"/> for a password file.</returns>
    private static PdfEncryptionRecipient[]? RecipientsFor(RecipientList list, PdfAccessPermissions permissions) => list switch
    {
        RecipientList.Empty => [],
        RecipientList.One => [new(Recipient, permissions)],
        RecipientList.Missing => [null!],
        RecipientList.NoCertificate => [new(null!, permissions)],
        _ => null,
    };

    /// <summary>A recipient may change a public-key file's protection only with the right to, whatever password is offered.</summary>
    /// <param name="bits">The recipient's permission bits.</param>
    /// <param name="password">A password.</param>
    /// <returns>Whether the authority follows the recipient's role.</returns>
    private static bool PublicKeyAuthorityFollowsTheRecipient(int bits, string password)
    {
        var published = PublicKeyPdf.Encrypted(PublicKeyCipher.Rc4, bits, true, Recipient);
        using var document = PdfDocumentReader.OpenWith(published, PdfOpenOptions.Default with { Certificate = Recipient });
        var described = PdfProtectionAuthority.Describe(document);
        var allowed = (bits & (int)PdfAccessPermissions.ChangeEncryption) != 0 || PdfPermissionBits.AllowsEverything(bits);
        return described is { IsPublicKey: true, Algorithm: null } && described.CanChange == allowed && PdfProtectionAuthority.IsAuthorised(document, password) == allowed;
    }

    /// <summary>Builds a one-page file.</summary>
    /// <returns>The file.</returns>
    private static byte[] PlainPage() =>
        new RawPdf()
            .Object(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .Object(MetadataObject, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .Object(ClaimSize, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>")
            .Table(ClaimSize + 1, RootEntry)
            .ToArray();

    /// <summary>Builds a file whose metadata claims a standard.</summary>
    /// <param name="properties">The XMP properties.</param>
    /// <returns>The file.</returns>
    private static byte[] Claiming(string properties)
    {
        var packet = "<?xpacket begin=\"\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?><x:xmpmeta xmlns:x=\"adobe:ns:meta/\">"
            + "<rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"><rdf:Description rdf:about=\"\" "
            + "xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\" xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\">"
            + $"{properties}</rdf:Description></rdf:RDF></x:xmpmeta><?xpacket end=\"w\"?>";
        return new RawPdf()
            .Object(1, "<< /Type /Catalog /Metadata 2 0 R >>")
            .Stream(MetadataObject, "/Type /Metadata /Subtype /XML", Encoding.UTF8.GetBytes(packet))
            .Table(ClaimSize, RootEntry)
            .ToArray();
    }

    /// <summary>Runs the check of a save over a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="options">The save options.</param>
    /// <param name="encryption">The encryption options.</param>
    /// <returns>What was thrown, or <see langword="null"/>.</returns>
    private static Exception? Check(byte[] file, in PdfCompactOptions options, PdfEncryptionOptions encryption) => Check(file, in options, encryption, string.Empty);

    /// <summary>Runs the check of a save over a file opened with a password.</summary>
    /// <param name="file">The file.</param>
    /// <param name="options">The save options.</param>
    /// <param name="encryption">The encryption options.</param>
    /// <param name="password">The password.</param>
    /// <returns>What was thrown, or <see langword="null"/>.</returns>
    private static Exception? Check(byte[] file, in PdfCompactOptions options, PdfEncryptionOptions encryption, string password)
    {
        var copy = options;
        using var store = StoreOpening.Open(file, password);
        return Error(() => PdfEncryptionRules.Check(store, in copy, encryption));
    }

    /// <summary>Gets what an action throws.</summary>
    /// <param name="action">The action.</param>
    /// <returns>The exception, or <see langword="null"/>.</returns>
    private static Exception? Error(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception exception) when (exception is ArgumentException or PdfException)
        {
            return exception;
        }
    }
}
