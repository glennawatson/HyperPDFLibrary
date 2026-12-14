// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Security;

/// <summary>Verifies signed ADEPT metadata and its separation from PDF document access.</summary>
public sealed class PdfAdeptLicenseTests
{
    /// <summary>A display grant without a condition.</summary>
    private const string PlainDisplay = "<display/>";

    /// <summary>Returns the verified account, PDF identifier and permission flags.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadReturnsTheSignedMetadata(CancellationToken cancellationToken)
    {
        var fixture = AdeptLicenseFixture.Create(PlainDisplay);
        using var source = new MemoryPdfByteSource(fixture.BuildPdf(fixture.Publication));
        var result = PdfAdeptLicense.Read(source, fixture.SignerPin, cancellationToken);

        await Assert.That(result.AccountId).IsEqualTo(fixture.Account);
        await Assert.That(result.PublicationId).IsEqualTo(fixture.Publication);
        await Assert.That(result.HasPlainDisplayGrant).IsTrue();
        await Assert.That(result.HasExcerptRule).IsTrue();
        await Assert.That(result.HasPrintRule).IsTrue();
    }

    /// <summary>Display permissions with an attribute or child condition require further validation.</summary>
    /// <param name="display">The signed display element.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<display limit=\"1\"/>")]
    [Arguments("<display><until>2000-01-01T00:00:00Z</until></display>")]
    [Arguments("<display/><display/>")]
    public async Task ReadDistinguishesAnUnsupportedDisplayGrant(string display, CancellationToken cancellationToken)
    {
        var fixture = AdeptLicenseFixture.Create(display);
        using var source = new MemoryPdfByteSource(fixture.BuildPdf(fixture.Publication));
        var result = PdfAdeptLicense.Read(source, fixture.SignerPin, cancellationToken);

        await Assert.That(result.HasPlainDisplayGrant).IsFalse();
    }

    /// <summary>A changed excerpt quota invalidates the entire signed token.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRejectsAnAlteredQuota(CancellationToken cancellationToken)
    {
        var fixture = AdeptLicenseFixture.Create(PlainDisplay);
        var altered = fixture with { Rights = fixture.Rights.Replace("max=\"6\"", "max=\"7\"", StringComparison.Ordinal) };
        using var source = new MemoryPdfByteSource(altered.BuildPdf(fixture.Publication));

        var exception = await Assert.That(() => PdfAdeptLicense.Read(source, fixture.SignerPin, cancellationToken)).Throws<PdfException>();
        await Assert.That(exception!.Message).Contains("signature");
    }

    /// <summary>A correctly signed token does not identify a different publication.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRejectsALicenceForADifferentPublication(CancellationToken cancellationToken)
    {
        var fixture = AdeptLicenseFixture.Create(PlainDisplay);
        using var source = new MemoryPdfByteSource(fixture.BuildPdf(Guid.NewGuid()));

        var exception = await Assert.That(() => PdfAdeptLicense.Read(source, fixture.SignerPin, cancellationToken)).Throws<PdfException>();
        await Assert.That(exception!.Message).Contains("different PDF publication");
    }

    /// <summary>Supplying a certificate inside the file does not make it trusted.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRejectsTheEmbeddedSignersCertificate(CancellationToken cancellationToken)
    {
        var fixture = AdeptLicenseFixture.Create(PlainDisplay);
        using var source = new MemoryPdfByteSource(fixture.BuildPdf(fixture.Publication));

        var exception = await Assert.That(() => PdfAdeptLicense.Read(source, string.Empty, cancellationToken)).Throws<PdfException>();
        await Assert.That(exception!.Message).Contains("untrusted");
    }

    /// <summary>The standard document API still rejects the ADEPT handler.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DocumentReaderRejectsTheProtectedPdf(CancellationToken cancellationToken)
    {
        var fixture = AdeptLicenseFixture.Create(PlainDisplay);
        using var source = new MemoryPdfByteSource(fixture.BuildPdf(fixture.Publication));

        var exception = await Assert.That(async () => await PdfDocumentReader.OpenWithAsync(source, false, PdfOpenOptions.Default, cancellationToken)).Throws<PdfException>();
        await Assert.That(exception!.Error).IsEqualTo(PdfError.Security);
        await Assert.That(exception.SecurityHandler).IsEqualTo("EBX_HANDLER");
    }

    /// <summary>An unsupported handler that the encryption dictionary does not name is reported without a name.</summary>
    /// <param name="filter">The /Filter entry, or nothing.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("/Filter 5")]
    public async Task DocumentReaderReportsAnUnnamedHandlerWithoutAName(string filter, CancellationToken cancellationToken)
    {
        var pdf = MiniPdf.BuildWithTrailer(
            "/Encrypt 3 0 R /ID [<00> <00>]",
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            $"<< {filter} /V 2 /R 3 >>");
        using var source = new MemoryPdfByteSource(pdf);

        var exception = await Assert.That(async () => await PdfDocumentReader.OpenWithAsync(source, false, PdfOpenOptions.Default, cancellationToken)).Throws<PdfException>();
        await Assert.That(exception!.Error).IsEqualTo(PdfError.Security);
        await Assert.That(exception.SecurityHandler).IsNull();
    }
}
