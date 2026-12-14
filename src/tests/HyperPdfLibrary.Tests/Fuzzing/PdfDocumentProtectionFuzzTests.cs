// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Pdf20;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks owner-authorised changes of protection and that a refused change writes no bytes.</summary>
public sealed class PdfDocumentProtectionFuzzTests
{
    /// <summary>The number of generated encryption and decryption cycles.</summary>
    private const int Samples = 16;

    /// <summary>Changing the copy's protection leaves the original untouched and preserves the page text.</summary>
    /// <returns>The generated encrypted copies.</returns>
    [Test]
    public Task OnlyAuthorisedChangesProduceACopy() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(
            static async (modern, asynchronous, accessible) =>
            {
                using var budget = FuzzInputs.Budget();
                using var source = new PdfPrefetcherFuzzTests.DeferredSource(EncryptionTestFiles.Plain());
                using var plain = PdfDocumentReader.OpenWith(source, false, PdfOpenOptions.Default);
                var options = new PdfEncryptionOptions
                {
                    Algorithm = modern ? PdfEncryptionAlgorithm.Aes256 : PdfEncryptionAlgorithm.Aes128,
                    UserPassword = EncryptionTestFiles.UserPassword,
                    OwnerPassword = EncryptionTestFiles.OwnerPassword,
                    Permissions = PdfAccessPermissions.Print | (accessible ? PdfAccessPermissions.ExtractForAccessibility : 0),
                };
                await using var encrypted = new MemoryStream();
                var added = asynchronous
                    ? await PdfDocumentProtection.ProtectAsync(plain, options, encrypted, budget.Token)
                    : PdfDocumentProtection.Protect(plain, options, encrypted);
                await Assert.That(added.Written).IsTrue();
                await Assert.That(added.Notes.Count).IsEqualTo(accessible ? 0 : 1);
                using var document = PdfDocumentReader.Open(encrypted.ToArray(), EncryptionTestFiles.UserPassword);
                var info = PdfDocumentProtection.GetProtection(document);
                await Assert.That(info.Role).IsEqualTo(PdfSecurityRole.User);
                await Assert.That(info.Algorithm).IsEqualTo(options.Algorithm);
                await Assert.That(PdfDocumentProtection.GetProtection(plain).IsProtected).IsFalse();
                await using var output = new MemoryStream();
                var refusal = asynchronous
                    ? await PdfDocumentProtection.RemoveProtectionAsync(document, output, budget.Token)
                    : PdfDocumentProtection.RemoveProtection(document, output);
                await Assert.That(refusal.Written).IsFalse();
                var change = asynchronous
                    ? await PdfDocumentProtection.ProtectAsync(document, options, null, output, budget.Token)
                    : PdfDocumentProtection.Protect(document, options, null, output);
                await Assert.That(change.Written).IsFalse();
                await Assert.That(output.Length).IsEqualTo(0);
                var stripped = asynchronous
                    ? await PdfDocumentProtection.RemoveProtectionAsync(document, EncryptionTestFiles.OwnerPassword, output, budget.Token)
                    : PdfDocumentProtection.RemoveProtection(document, EncryptionTestFiles.OwnerPassword, output);
                await Assert.That(stripped.Written).IsTrue();
                await Assert.That(EncryptionTestFiles.ReadText(output.ToArray(), null)).Contains(EncryptionTestFiles.PageText);
                await Assert.That(document.IsEncrypted).IsTrue();
            },
            iter: Samples);

    /// <summary>Archival declarations and signatures are preserved by refusing to encrypt the source.</summary>
    [Test]
    public void ProtectedClaimsAreNotInvalidated() =>
        Gen.Bool.Sample(static signed =>
        {
            var pdf = ConformancePdf.Page();
            ConformancePdf.Claim(pdf, 1, "B", null);
            using var document = PdfDocumentReader.Open(signed ? Pdf20TestPdf.Permissions("UR3") : pdf.ToBytes(), null);
            using var output = new MemoryStream();
            var result = PdfDocumentProtection.Protect(document, new(), output);
            return !result.Written && result.Refusal!.Contains(signed ? "signed" : "PDF/A", StringComparison.Ordinal)
                && !PdfDocumentProtection.RemoveProtection(document, output).Written && output.Length == 0;
        });
}
