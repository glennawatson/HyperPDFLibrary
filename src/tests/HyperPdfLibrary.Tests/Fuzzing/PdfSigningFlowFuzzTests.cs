// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Signing;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Security;
using HyperPdfLibrary.Tests.Signatures;
using HyperPdfLibrary.Tests.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Drives signing through reservations that are too small and containers that do not belong.</summary>
public sealed class PdfSigningFlowFuzzTests
{
    /// <summary>The number of generated flows; each signs for real.</summary>
    private const int Samples = 24;

    /// <summary>The largest first reservation that is too small for any signature.</summary>
    private const int TooSmall = 64;

    /// <summary>Bytes that are not a signature container.</summary>
    private static readonly byte[] NotAContainer = [1, 2, 3];

    /// <summary>The container a completion is given.</summary>
    private enum Container
    {
        /// <summary>The container for this signature.</summary>
        Matching = 0,

        /// <summary>Bytes that are not a container.</summary>
        Garbage = 1,

        /// <summary>More bytes than were reserved.</summary>
        Oversized = 2,
    }

    /// <summary>A signature that does not fit is built again with more room.</summary>
    /// <param name="cancellationToken">Cancels signing.</param>
    /// <returns>A task.</returns>
    [Test]
    public Task SmallReservationsGrow(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, TooSmall], Gen.Bool).SampleAsync(
            async (capacity, asynchronous) =>
            {
                using var document = PdfDocumentReader.Open(SignatureFixtures.Blank(), null);
                var signer = new PdfCertificateSigner(SignatureFixtures.Signer);
                var planned = PdfSigningEngine.PlanOrThrow(document, PdfSigningOptions.Default, PdfSignerIdentity.From(signer));
                using var workspace = PdfSigningWorkspace.Open(document);
                var result = asynchronous
                    ? await PdfDocumentSigning.SignWithinAsync(workspace, planned, PdfSigningOptions.Default, signer, capacity, cancellationToken)
                    : PdfDocumentSigning.SignWithin(workspace, planned, PdfSigningOptions.Default, signer, capacity);

                await Assert.That(result.Attempts).IsGreaterThan(1);
                await Assert.That(SigningFixtures.Validate(result.Bytes, SignatureFixtures.Signer)[0].SignatureValid).IsTrue();
            },
            iter: Samples);

    /// <summary>A signer whose value keeps growing is given up on, and a timestamp is refused without a network request.</summary>
    /// <param name="cancellationToken">Cancels signing.</param>
    /// <returns>A task.</returns>
    [Test]
    public Task SignaturesThatNeverFitAreRefused(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, TooSmall], Gen.Char.AlphaNumeric.Array[0, TooSmall]).SampleAsync(
            async (extra, reason) =>
            {
                using var document = PdfDocumentReader.Open(SignatureFixtures.Blank(), null);
                using var authority = new TestTimestampAuthority(SigningFixtures.Time);
                var options = PdfSigningOptions.Default with { VerifyOutput = false, Reason = new(reason) };
                var timestamped = options with { Timestamp = new TimestamperClient(authority) };
                var signer = new PdfCertificateSigner(SignatureFixtures.Signer);
                var growing = new GrowingProvider(extra);

                await Assert.That(async () => await PdfDocumentSigning.SignAsync(document, options, growing, cancellationToken)).Throws<PdfException>();
                await Assert.That(() => PdfDocumentSigning.Sign(document, timestamped, signer)).Throws<InvalidOperationException>();
            },
            iter: 1 + 1);

    /// <summary>A pending signature takes only its own container, and stays usable when nothing was written.</summary>
    /// <param name="cancellationToken">Cancels signing.</param>
    /// <returns>A task.</returns>
    [Test]
    public Task PendingSignaturesTakeTheirOwnContainer(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Enum<Container>(), Gen.Bool, Gen.Bool, Gen.Bool).SampleAsync(
            (given, timestamped, protectedByMac, cancelled) => CompletesAsync(given, new(timestamped, protectedByMac, cancelled), cancellationToken),
            iter: Samples);

    /// <summary>A matching container takes a timestamp, whether or not the caller cancels as the token arrives.</summary>
    /// <param name="cancellationToken">Cancels signing.</param>
    /// <returns>A task.</returns>
    [Test]
    public Task MatchingContainersAreTimestamped(CancellationToken cancellationToken) =>
        Gen.Bool.SampleAsync(
            async protectedByMac =>
            {
                await CompletesAsync(Container.Matching, new(true, protectedByMac, false), cancellationToken);
                await CompletesAsync(Container.Matching, new(true, !protectedByMac, true), cancellationToken);
            },
            iter: 1 + 1);

    /// <summary>Prepares a signature and completes it with a container.</summary>
    /// <param name="given">The container.</param>
    /// <param name="shape">How the signature is prepared and completed.</param>
    /// <param name="cancellationToken">Cancels signing.</param>
    /// <returns>A task.</returns>
    private static async Task CompletesAsync(Container given, Completion shape, CancellationToken cancellationToken)
    {
        var protection = MacProtection.Standard(false, MacProtection.MacRequired);
        var file = shape.ProtectedByMac ? MacPdf.Create(protection, MacToken.Sha256, true) : SignatureFixtures.Blank();
        using var document = PdfDocumentReader.Open(file, shape.ProtectedByMac ? AesGcmPdf.OwnerPassword : null);
        using var authority = new TestTimestampAuthority(SigningFixtures.Time);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var client = new CancellingClient(new TimestamperClient(authority), shape.Cancelled ? cancel : null);
        var options = PdfSigningOptions.Default with { Timestamp = shape.Timestamped ? client : null };
        var signer = new PdfCertificateSigner(SignatureFixtures.Signer);
        var pending = await PdfDocumentSigning.PrepareAsync(document, options, PdfSignerIdentity.From(signer), cancellationToken);
        var signature = signer.Sign(pending.SignedAttributes, pending.Digest);
        var container = given switch
        {
            Container.Matching => PdfCmsBuilder.Assemble(pending.Spec, pending.SignedAttributes, signature, []),
            Container.Garbage => NotAContainer,
            _ => new byte[pending.ContentsCapacity + 1],
        };

        try
        {
            var result = await PdfDocumentSigning.CompleteWithContainerAsync(pending, container, cancel.Token);
            await Assert.That(given).IsEqualTo(Container.Matching);
            await Assert.That(result.Bytes.Length).IsGreaterThan(file.Length);
        }
        catch (OperationCanceledException)
        {
            await Assert.That(shape.Cancelled && shape.Timestamped).IsTrue();
        }
        catch (PdfException)
        {
            await Assert.That(given).IsNotEqualTo(Container.Matching);
        }
    }

    /// <summary>A timestamp client that can cancel the caller while answering.</summary>
    /// <param name="inner">The client.</param>
    /// <param name="cancel">The source to cancel, or <see langword="null"/>.</param>
    private sealed class CancellingClient(IPdfTimestampClient inner, CancellationTokenSource? cancel) : IPdfTimestampClient
    {
        /// <inheritdoc/>
        public int EstimatedTokenSize => inner.EstimatedTokenSize;

        /// <inheritdoc/>
        public async ValueTask<byte[]> TimestampAsync(ReadOnlyMemory<byte> hash, PdfDigestMethod digest, CancellationToken cancellationToken)
        {
            var token = await inner.TimestampAsync(hash, digest, cancellationToken);
            if (cancel is not null)
            {
                await cancel.CancelAsync();
            }

            return token;
        }
    }

    /// <summary>A signer whose value is larger every time it is asked.</summary>
    /// <param name="extra">Bytes added to the first value.</param>
    private sealed class GrowingProvider(int extra) : IPdfSignatureProvider
    {
        /// <summary>The growth of a signature that never fits.</summary>
        private const int Growth = 4;

        /// <summary>The size of the next value.</summary>
        private int _size = (TooSmall * TooSmall * Growth) + extra;

        /// <inheritdoc/>
        public IReadOnlyList<byte[]> Certificates { get; } = [SignatureFixtures.Signer.RawData];

        /// <inheritdoc/>
        public PdfSignatureAlgorithm Algorithm => PdfSignatureAlgorithm.RsaPkcs1;

        /// <inheritdoc/>
        public ValueTask<byte[]> SignAsync(ReadOnlyMemory<byte> data, PdfDigestMethod digest, CancellationToken cancellationToken)
        {
            _size *= Growth;
            return new(new byte[_size]);
        }
    }

    /// <summary>How a pending signature is prepared and completed.</summary>
    /// <param name="Timestamped">Whether a timestamp is added.</param>
    /// <param name="ProtectedByMac">Whether the document carries a PDF MAC.</param>
    /// <param name="Cancelled">Whether the caller cancels while the timestamp is made.</param>
    private sealed record Completion(bool Timestamped, bool ProtectedByMac, bool Cancelled);
}
