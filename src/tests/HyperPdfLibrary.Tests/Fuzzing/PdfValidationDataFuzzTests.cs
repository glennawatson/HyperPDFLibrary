// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Signatures;
using HyperPdfLibrary.Tests.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Collects validation data for every kind of signature container a file can carry.</summary>
public sealed class PdfValidationDataFuzzTests
{
    /// <summary>The extra room a container made apart from the library needs.</summary>
    private const int TimestampRoom = 16_384;

    /// <summary>The longest generated certificate name.</summary>
    private const int LongestName = 8;

    /// <summary>The signature timestamp attribute.</summary>
    private const string TimestampTokenOid = "1.2.840.113549.1.9.16.2.14";

    /// <summary>A sequence that says it is longer than the room for any signature, so it is not an encoded value.</summary>
    private static readonly byte[] NotAContainer = [0x30, 0x84, 0x7F, 0xFF, 0xFF, 0xFF];

    /// <summary>An encoded sequence with nothing in it.</summary>
    private static readonly byte[] EmptySequence = [0x30, 0x00];

    /// <summary>What the signature field holds.</summary>
    private enum Contents
    {
        /// <summary>A signature with its certificate.</summary>
        Signed = 0,

        /// <summary>A signature with a timestamp.</summary>
        Timestamped = 1,

        /// <summary>A timestamp that does not carry its authority's certificate.</summary>
        TimestampWithoutCertificate = 2,

        /// <summary>A signature that does not carry its certificate.</summary>
        WithoutCertificate = 3,

        /// <summary>A container with certificates and no signer.</summary>
        WithoutSigner = 4,

        /// <summary>Bytes that are not a container.</summary>
        Garbage = 5,

        /// <summary>A field nobody signed.</summary>
        Unsigned = 6,

        /// <summary>An encoded value that is not a container.</summary>
        EmptySequence = 7,
    }

    /// <summary>Only containers with a signer give data, and data already stored is offered to the next collection.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task.</returns>
    [Test]
    public Task OnlySignedContainersGiveData(CancellationToken cancellationToken) =>
        Gen.Char.AlphaNumeric.Array[1, LongestName].SampleAsync(letters => CollectsFromEveryContainerAsync(new(letters), cancellationToken), iter: 1);

    /// <summary>Signs a file with each kind of container and checks what is collected for it.</summary>
    /// <param name="name">A name the certificates carry.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task.</returns>
    private static async Task CollectsFromEveryContainerAsync(string name, CancellationToken cancellationToken)
    {
        using var authority = PdfSigning.CreateCertificate($"Fuzz Root {name}", null, true, TimeProvider.System);
        using var signer = PdfSigning.CreateCertificate($"Fuzz Signer {name}", authority, false, TimeProvider.System);
        foreach (var contents in Enum.GetValues<Contents>())
        {
            var file = await FileAsync(contents, signer, cancellationToken);
            var expected = contents is Contents.WithoutSigner or Contents.Garbage or Contents.Unsigned or Contents.EmptySequence ? 0 : 1;
            Source[] sources = [new(authority.RawData, true), new(authority.RawData, false), new(null, true), new(null, false)];
            foreach (var source in sources)
            {
                using var document = PdfDocumentReader.Open(file, null);
                var collected = await PdfDocumentSigning.CollectValidationDataAsync(document, source, cancellationToken);
                await Assert.That(collected.Count).IsEqualTo(expected);

                var updated = await PdfDocumentSigning.AddValidationDataAsync(document, collected, true, cancellationToken);
                using var reopened = PdfDocumentReader.Open(updated.Bytes, null);
                var again = await PdfDocumentSigning.CollectValidationDataAsync(reopened, source, cancellationToken);
                await Assert.That(again.Count).IsEqualTo(expected);
            }
        }
    }

    /// <summary>Makes a file whose one signature field holds the given contents.</summary>
    /// <param name="contents">What the field holds.</param>
    /// <param name="signer">The signing certificate.</param>
    /// <param name="cancellationToken">Cancels signing.</param>
    /// <returns>The file.</returns>
    private static async Task<byte[]> FileAsync(Contents contents, X509Certificate2 signer, CancellationToken cancellationToken)
    {
        if (contents == Contents.Unsigned)
        {
            return SigningFixtures.WithEmptyField(string.Empty);
        }

        using var document = PdfDocumentReader.Open(SignatureFixtures.Blank(), null);
        var options = PdfSigningOptions.Default with { VerifyOutput = false, Headroom = TimestampRoom };
        var pending = await PdfDocumentSigning.PrepareAsync(document, options, PdfSignerIdentity.From(new PdfCertificateSigner(signer)), cancellationToken);
        var container = await ContainerAsync(contents, signer, cancellationToken);
        var result = await PdfDocumentSigning.CompleteWithContainerAsync(pending, container, cancellationToken);
        return result.Bytes;
    }

    /// <summary>Makes a signature container of one kind. Its digest does not matter to collection.</summary>
    /// <param name="contents">The kind.</param>
    /// <param name="signer">The signing certificate.</param>
    /// <param name="cancellationToken">Cancels the timestamp.</param>
    /// <returns>The container.</returns>
    private static async Task<byte[]> ContainerAsync(Contents contents, X509Certificate2 signer, CancellationToken cancellationToken)
    {
        if (contents == Contents.Garbage)
        {
            return NotAContainer;
        }

        if (contents == Contents.EmptySequence)
        {
            return EmptySequence;
        }

        if (contents == Contents.WithoutSigner)
        {
            return new X509Certificate2Collection(signer).Export(X509ContentType.Pkcs7)!;
        }

        var cms = new SignedCms(new(signer.RawData), true);
        var include = contents == Contents.WithoutCertificate ? X509IncludeOption.None : X509IncludeOption.EndCertOnly;
        cms.ComputeSignature(new(signer) { IncludeOption = include }, true);
        if (contents is Contents.Timestamped or Contents.TimestampWithoutCertificate)
        {
            using var stamps = new TestTimestampAuthority(SigningFixtures.Time) { IncludeCertificate = contents == Contents.Timestamped };
            var token = await stamps.TimestampAsync(cms.SignerInfos[0].GetSignature(), cancellationToken);
            cms.SignerInfos[0].AddUnsignedAttribute(new(TimestampTokenOid, token));
        }

        return cms.Encode();
    }

    /// <summary>A revocation source that answers with fixed data.</summary>
    /// <param name="known">The issuer to return, or <see langword="null"/>.</param>
    /// <param name="online">Whether it answers with an OCSP response rather than a list.</param>
    private sealed class Source(byte[]? known, bool online) : IPdfRevocationSource
    {
        /// <summary>The bytes of every revocation answer.</summary>
        private static readonly byte[] Answer = [0x30, 0x00];

        /// <inheritdoc/>
        public ValueTask<byte[]?> GetOcspResponseAsync(byte[] certificate, byte[] issuer, CancellationToken cancellationToken) =>
            ValueTask.FromResult(online ? Answer : null);

        /// <inheritdoc/>
        public ValueTask<byte[]?> GetCrlAsync(byte[] certificate, CancellationToken cancellationToken) => ValueTask.FromResult<byte[]?>(Answer);

        /// <inheritdoc/>
        public ValueTask<byte[]?> GetIssuerAsync(byte[] certificate, CancellationToken cancellationToken) => ValueTask.FromResult(known);
    }
}
