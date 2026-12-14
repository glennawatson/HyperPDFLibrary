// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Signatures;
using HyperPdfLibrary.Tests.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks baseline levels against the evidence actually saved in successive signed revisions.</summary>
public sealed class PdfPadesReaderFuzzTests
{
    /// <summary>Number of signing scenarios with distinct field names and evidence combinations.</summary>
    private const int Samples = 12;

    /// <summary>Signing, saving validation data and adding an archive timestamp leave a single report for the original signature.</summary>
    /// <param name="cancellationToken">Cancels signing and timestamping.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public async Task LevelsRequireAllEarlierEvidence(CancellationToken cancellationToken)
    {
        using var authority = new TestTimestampAuthority(SigningFixtures.Time);
        var client = new TimestamperClient(authority);
        var signer = new PdfCertificateSigner(SignatureFixtures.Signer);
        await Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).SampleAsync(
            async (suffix, cades, embedded, saveData) =>
            {
                var field = $"Review{suffix}";
                var options = new PdfSigningOptions
                {
                    Format = cades ? PdfSignatureFormat.CadesDetached : PdfSignatureFormat.Pkcs7Detached,
                    NewFieldName = field,
                    Timestamp = embedded ? client : null,
                    SigningTime = SigningFixtures.Time,
                };
                using var original = PdfDocumentReader.Open(SignatureFixtures.Blank(), null);
                var signed = await PdfDocumentSigning.SignAsync(original, options, signer, cancellationToken);
                using var signedDocument = PdfDocumentReader.Open(signed.Bytes, null);
                var expected = embedded ? PdfPadesLevel.BaselineT : PdfPadesLevel.BaselineB;
                await Check(signedDocument, cades ? expected : PdfPadesLevel.None, field);
                var contents = PdfDocumentAttachments.GetSignatures(signedDocument).Single().Contents;
                PdfSignatureValidationData[] data = [new(contents, [SignatureFixtures.Signer.RawData], [], [[0x30, 0x00]])];
                var bytes = saveData
                    ? (await PdfDocumentSigning.AddValidationDataAsync(signedDocument, data, true, cancellationToken)).Bytes
                    : signed.Bytes;
                using var withEvidence = PdfDocumentReader.Open(bytes, null);
                var archive = await PdfDocumentSigning.AddDocumentTimestampAsync(withEvidence, new() { Timestamp = client }, cancellationToken);
                using var stamped = PdfDocumentReader.Open(archive.Bytes, null);
                var archivedLevel = saveData ? PdfPadesLevel.BaselineLta : PdfPadesLevel.BaselineT;
                await Check(stamped, cades ? archivedLevel : PdfPadesLevel.None, field);
                var renewal = await PdfDocumentSigning.AddDocumentTimestampAsync(stamped, new() { Timestamp = client }, cancellationToken);
                using var renewed = PdfDocumentReader.Open(renewal.Bytes, null);
                await Check(renewed, cades ? archivedLevel : PdfPadesLevel.None, field);
            },
            iter: Samples,
            threads: 1);
    }

    /// <summary>Checks the level, validity, identity and all reported barriers to the next level.</summary>
    /// <param name="document">The revision to classify.</param>
    /// <param name="expected">The highest level whose evidence was supplied.</param>
    /// <param name="field">The original signature field.</param>
    /// <returns>The assertions.</returns>
    private static async Task Check(PdfDocument document, PdfPadesLevel expected, string field)
    {
        var report = PdfPadesReader.Read(document).Single();
        await Assert.That(report.Level).IsEqualTo(expected);
        await Assert.That(report.FieldName).IsEqualTo(field);
        await Assert.That(report.IsCryptographicallyValid).IsTrue();
        await Assert.That(report.NotPerformed.Length).IsGreaterThan(0);
        await Assert.That(report.WhyNotNextLevel().SequenceEqual(report.Findings.Where(f => f.Level == expected + 1 && !f.Passed))).IsTrue();
    }
}
