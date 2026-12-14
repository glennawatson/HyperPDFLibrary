// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the trust and publication binding of signed licence metadata, without opening protected pages.</summary>
public sealed class PdfAdeptLicenseFuzzTests
{
    /// <summary>The number of file reads and signature verifications to sample.</summary>
    private const int Samples = 16;

    /// <summary>Unknown service metadata does not alter a signed grant; the public file API never trusts the test certificate.</summary>
    /// <param name="cancellationToken">Cancels file and licence reads.</param>
    /// <returns>The sampled reads.</returns>
    /// <remarks>A successful read with the built-in pin requires the vendor's signing key. The same reader is exercised with an independently pinned test signer.</remarks>
    [Test]
    public async Task ReadsOnlyThePinnedPublication(CancellationToken cancellationToken)
    {
        var fixture = AdeptLicenseFixture.Create("<display/>");
        await Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(
            async (value, extra) =>
            {
                var note = $"<note>{value}</note>";
                var rights = extra ? fixture.Rights.Replace("<licenseServiceInfo>", $"<licenseServiceInfo>{note}", StringComparison.Ordinal) : fixture.Rights;
                var file = (fixture with { Rights = rights }).BuildPdf(fixture.Publication);
                using var bytes = new MemoryPdfByteSource(file);
                var result = PdfAdeptLicense.Read(bytes, fixture.SignerPin, cancellationToken);
                await Assert.That(result.AccountId).IsEqualTo(fixture.Account);
                await Assert.That(result.PublicationId).IsEqualTo(fixture.Publication);
                await Assert.That(result.HasPlainDisplayGrant && result.HasPrintRule && result.HasExcerptRule).IsTrue();
                var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.pdf");
                try
                {
                    await File.WriteAllBytesAsync(path, file, cancellationToken);
                    var error = await Assert.That(() => PdfAdeptLicense.Read(path, cancellationToken)).Throws<PdfException>();
                    await Assert.That(error!.Message).Contains("untrusted");
                    await Assert.That(PdfAdeptLicense.Read(path, fixture.SignerPin, cancellationToken).AccountId).IsEqualTo(fixture.Account);
                }
                finally
                {
                    File.Delete(path);
                }
            },
            iter: Samples);
    }

    /// <summary>Required XML elements must be present once, and an incomplete service record cannot supply a signer.</summary>
    [Test]
    public void RejectsMissingAndDuplicateLicenceFields() =>
        Gen.OneOf(
            string.Empty,
            "<licenseToken/>",
            "<licenseServiceInfo/>",
            "<licenseToken><user>a</user><user>b</user></licenseToken>",
            "<licenseToken><permissions/><permissions/></licenseToken>",
            "<licenseServiceInfo><other/></licenseServiceInfo><licenseServiceInfo/>",
            "<licenseToken><other/><permissions/></licenseToken><licenseToken/>",
            "<licenseToken><user> </user><permissions/></licenseToken>").Sample(static body =>
        {
            var xml = $"<rights xmlns=\"http://ns.adobe.com/adept\">{body}</rights>";
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
            try
            {
                _ = AdeptLicenseXml.Read(stream, Guid.Empty, string.Empty, CancellationToken.None);
                return false;
            }
            catch (PdfException exception)
            {
                return exception.Error == PdfError.Security;
            }
        });
}
