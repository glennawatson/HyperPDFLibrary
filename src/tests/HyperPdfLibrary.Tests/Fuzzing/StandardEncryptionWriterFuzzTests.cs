// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Pdf20;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that password encryption preserves content, grants the correct roles, and protects metadata as requested.</summary>
public sealed class StandardEncryptionWriterFuzzTests
{
    /// <summary>The number of generated password pairs and file layouts to check.</summary>
    private const int Samples = 12;

    /// <summary>A user's password opens the file but cannot remove the owner's restrictions.</summary>
    /// <remarks>Platforms without AES-GCM cannot write revision 7. The remaining revisions run everywhere.</remarks>
    [Test]
    public void UserAndOwnerRightsSurviveTheWrittenFile() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Enum<PdfEncryptionAlgorithm>()).Sample(
            static (suffix, metadata, packed, selected) =>
            {
                var algorithm = selected == PdfEncryptionAlgorithm.Aes256Gcm && !AesGcm.IsSupported ? PdfEncryptionAlgorithm.Aes256 : selected;
                var options = new PdfEncryptionOptions
                {
                    Algorithm = algorithm,
                    OwnerPassword = $"{EncryptionTestFiles.OwnerPassword}{suffix:X2}",
                    UserPassword = $"{EncryptionTestFiles.UserPassword}{suffix:X2}",
                    EncryptMetadata = metadata,
                    Permissions = PdfAccessPermissions.Print,
                };
                var file = EncryptionTestFiles.Encrypt(EncryptionTestFiles.WithMetadata(), options, packed);
                using var user = PdfDocumentReader.Open(file, options.UserPassword);
                using var owner = PdfDocumentReader.Open(file, options.OwnerPassword);
                var userInfo = PdfDocumentProtection.GetProtection(user);
                var ownerInfo = PdfDocumentProtection.GetProtection(owner);
                var conversion = Pdf20ConversionSource.Check(user, new(false, true));
                using var denied = new MemoryStream();
                var removal = PdfDocumentProtection.RemoveProtection(user, denied);
                return userInfo.IsProtected && !userInfo.IsPublicKey && userInfo.Algorithm == algorithm && userInfo.EncryptMetadata == metadata
                    && userInfo.Role == PdfSecurityRole.User && !userInfo.CanChange && ownerInfo.Role == PdfSecurityRole.Owner && ownerInfo.CanChange
                    && PdfDocumentMetadata.GetXmp(user)?.Title == EncryptionTestFiles.MetadataMarker && conversion?.Result.Problems.Single().Clause == "7.6.1"
                    && !removal.Written && denied.Length == 0;
            },
            iter: Samples);
}
