// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks RSA and elliptic-curve recipients reading the same encrypted pages with different permissions.</summary>
public sealed class PublicKeyEncryptionWriterFuzzTests
{
    /// <summary>The number of generated combinations of cipher, metadata flag and file layout.</summary>
    private const int Samples = 12;

    /// <summary>Each recipient unlocks the same text but only the recipient granted management rights can change the protection.</summary>
    [Test]
    public void RecipientRightsStaySeparate()
    {
        using var reader = RecipientCertificates.Rsa();
        using var manager = RecipientCertificates.EllipticCurve(ECCurve.NamedCurves.nistP256);
        using var readerPublic = RecipientCertificates.PublicOnly(reader);
        using var managerPublic = RecipientCertificates.PublicOnly(manager);
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            (use128, encryptedMetadata, packed) =>
            {
                var algorithm = use128 ? PdfEncryptionAlgorithm.Aes128 : PdfEncryptionAlgorithm.Aes256;
                var options = new PdfEncryptionOptions
                {
                    Algorithm = algorithm,
                    Recipients = [new(readerPublic, PdfAccessPermissions.Print), new(managerPublic, PdfAccessPermissions.All | PdfAccessPermissions.ChangeEncryption)],
                    EncryptMetadata = encryptedMetadata,
                };
                var file = EncryptionTestFiles.Encrypt(EncryptionTestFiles.Plain(), options, packed);
                using var read = PdfDocumentReader.OpenWith(file, new PdfOpenOptions { Certificate = reader });
                using var own = PdfDocumentReader.OpenWith(file, new PdfOpenOptions { Certificate = manager });
                var restricted = PdfDocumentProtection.GetProtection(read);
                var unrestricted = PdfDocumentProtection.GetProtection(own);
                return restricted.IsPublicKey && restricted.Role == PdfSecurityRole.User && !restricted.CanChange
                    && unrestricted.IsPublicKey && unrestricted.Role == PdfSecurityRole.Owner && unrestricted.CanChange
                    && PdfDocumentText.GetTextPage(read, 0).Text.Contains(EncryptionTestFiles.PageText, StringComparison.Ordinal)
                    && PdfDocumentText.GetTextPage(own, 0).Text == PdfDocumentText.GetTextPage(read, 0).Text;
            },
            iter: Samples,
            threads: 1);
    }
}
