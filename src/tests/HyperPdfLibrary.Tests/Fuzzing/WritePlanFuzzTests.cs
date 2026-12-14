// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.PdfUa;
using HyperPdfLibrary.Security;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Accessibility;
using HyperPdfLibrary.Tests.PdfUa;
using HyperPdfLibrary.Tests.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the asynchronous and synchronous writes of every kind of plan give the same file.</summary>
public sealed class WritePlanFuzzTests
{
    /// <summary>The number of generated plans to write.</summary>
    private const int Samples = 60;

    /// <summary>The largest file copied, several copy chunks long.</summary>
    private const int LargestFile = 200_000;

    /// <summary>The most bytes a source claims beyond what it can read.</summary>
    private const int MostMissing = 1000;

    /// <summary>The number of files rewritten.</summary>
    private const int Claims = 6;

    /// <summary>The longest generated password.</summary>
    private const int LongestPassword = 16;

    /// <summary>The claimed file that is protected by a password.</summary>
    private const int Protected = 2;

    /// <summary>The file that claims no level.</summary>
    private const int Unclaimed = 3;

    /// <summary>An unchanged file is copied byte for byte, up to the end of what can be read.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task CopiesAreExact() =>
        Gen.Select(Gen.Int[0, LargestFile], Gen.OneOf(Gen.Const(0), Gen.Int[1, MostMissing]), Gen.Byte).SampleAsync(
            static async (length, missing, seed) =>
            {
                var data = new byte[length];
                data.AsSpan().Fill(seed);
                var resources = new OptimizerResources();
                using var source = new ShortSource(data, missing);
                await using var written = new MemoryStream();
                await using var awaited = new MemoryStream();
                var plan = WritePlan.Copy(source, resources);
                var count = plan.WriteTo(written, CancellationToken.None);
                plan.Dispose();
                plan.Dispose();
                var again = WritePlan.Copy(source, resources);
                var countAgain = await again.WriteToAsync(awaited, CancellationToken.None);
                again.Dispose();
                return count == length && countAgain == length && written.ToArray().AsSpan().SequenceEqual(data) && awaited.ToArray().AsSpan().SequenceEqual(data);
            },
            iter: Samples);

    /// <summary>An incremental update is the same whichever way it is written.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task UpdatesMatch() =>
        Gen.Int[1, MostMissing].SampleAsync(
            static async value =>
            {
                var file = TestPdf.Create(1);
                using var first = StoreOpening.Open(file, null);
                using var second = StoreOpening.Open(file, null);
                _ = StoreEditing.Add(first, PdfValue.FromInteger(value));
                _ = StoreEditing.Add(second, PdfValue.FromInteger(value));
                var resources = new OptimizerResources();
                await using var written = new MemoryStream();
                await using var awaited = new MemoryStream();
                using (var plan = WritePlan.Incremental(first, resources))
                {
                    _ = plan.WriteTo(written, CancellationToken.None);
                }

                using (var plan = WritePlan.Incremental(second, resources))
                {
                    _ = await plan.WriteToAsync(awaited, CancellationToken.None);
                }

                return written.Length > file.Length && written.Length == awaited.Length;
            },
            iter: Samples);

    /// <summary>A rewrite is written whether it claims no level, or its claim is kept, repaired or removed.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task ClaimedRewritesAreWritten() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Range(0, Claims - 1)), Gen.Const(shape.Flag()))).SampleAsync(
            static async (claim, asynchronous) =>
            {
                var password = TestPasswords.Create();
                using var document = PdfDocumentReader.Open(Claimed(claim, password), claim == Protected ? password : null);
                var first = await RewriteAsync(document, asynchronous);

                // The second write takes the pooled plan, with the buffer the first one checked its file in.
                var second = await RewriteAsync(document, asynchronous);
                return first > 0 && second > 0;
            },
            iter: Samples);

    /// <summary>A file kept behind its password loses a PDF/A claim, which encryption makes false.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task ProtectedRewritesDropTheirPdfAClaim() =>
        Gen.Select(Gen.Char.AlphaNumeric.Array[1, LongestPassword], Gen.Bool, Gen.OneOf(Gen.Const(PdfEncryptionAlgorithm.Aes128), Gen.Const(PdfEncryptionAlgorithm.Aes256))).SampleAsync(
            static async (letters, objectStreams, algorithm) =>
            {
                var password = new string(letters);
                using var document = PdfDocumentReader.Open(LockedPdfA(password, algorithm), password);
                await using var output = new MemoryStream();
                var options = PdfOptimizeOptions.Smaller with { UseObjectStreams = objectStreams };

                var report = await PdfOptimizer.OptimizeAsync(document, output, options, null, CancellationToken.None);

                using var written = PdfDocumentReader.Open(output.ToArray(), password);
                return written.IsEncrypted && PdfAValidator.ClaimedLevel(written) is null && report.PdfAClaim is { Removed: true };
            },
            iter: Claims);

    /// <summary>Optimises a document into memory, removing a PDF/UA-1 claim that cannot be kept.</summary>
    /// <param name="document">The document.</param>
    /// <param name="asynchronous">Whether to write asynchronously.</param>
    /// <returns>The bytes written.</returns>
    private static async Task<long> RewriteAsync(PdfDocument document, bool asynchronous)
    {
        await using var output = new MemoryStream();
        var options = PdfOptimizeOptions.Smaller with { UnmetPdfUaClaim = PdfUaUnmetClaimAction.RemoveClaim };
        _ = asynchronous
            ? await PdfOptimizer.OptimizeAsync(document, output, options, null, CancellationToken.None)
            : PdfOptimizer.Optimize(document, output, options);
        return output.Length;
    }

    /// <summary>
    /// Builds a protected file that claims PDF/A, which only another tool would write: the claim is spelled wrong while
    /// encrypting, with the metadata left readable, and then put right in place.
    /// </summary>
    /// <param name="password">The password that opens it.</param>
    /// <param name="algorithm">The encryption.</param>
    /// <returns>The file.</returns>
    private static byte[] LockedPdfA(string password, PdfEncryptionAlgorithm algorithm)
    {
        var plain = TestPdf.CreateWithFalsePdfAClaim();
        Rename(plain, "pdfaid:part"u8, "pdfaid:qart"u8);
        var file = EncryptionTestFiles.Encrypt(
            plain,
            new() { Algorithm = algorithm, UserPassword = password, OwnerPassword = TestPasswords.Create(), EncryptMetadata = false },
            false);
        Rename(file, "pdfaid:qart"u8, "pdfaid:part"u8);
        return file;
    }

    /// <summary>Replaces every copy of a name with another of the same length.</summary>
    /// <param name="file">The bytes, changed in place.</param>
    /// <param name="from">The name to find.</param>
    /// <param name="to">The name to write.</param>
    private static void Rename(Span<byte> file, ReadOnlySpan<byte> from, ReadOnlySpan<byte> to)
    {
        for (var at = file.IndexOf(from); at >= 0; at = file.IndexOf(from))
        {
            to.CopyTo(file[at..]);
        }
    }

    /// <summary>Builds a file that claims a level.</summary>
    /// <param name="claim">Which file.</param>
    /// <param name="password">The password of the protected file.</param>
    /// <returns>The file.</returns>
    private static byte[] Claimed(int claim, string password) => claim switch
    {
        Protected => EncryptionTestFiles.Encrypt(
            PdfUaClaimGuardTests.CreateClaimed(),
            new() { Algorithm = PdfEncryptionAlgorithm.Aes128, UserPassword = password, OwnerPassword = TestPasswords.Create() },
            false),
        0 => PdfUaClaimGuardTests.CreateClaimed(),
        1 => AccessibilityPdfs.Build(new() { Tree = false }),
        Unclaimed => TestPdf.Create(1),
        Claims - 1 => TestPdf.CreateWithFalsePdfAClaim(),
        _ => TestPdf.CreateWithUnrepairablePdfAClaim(),
    };

    /// <summary>A source that claims more bytes than it can read.</summary>
    /// <param name="data">The readable bytes.</param>
    /// <param name="missing">The bytes claimed beyond them.</param>
    private sealed class ShortSource(byte[] data, int missing) : PdfByteSource
    {
        /// <inheritdoc/>
        public override long Length => data.Length + missing;

        /// <inheritdoc/>
        private protected override int ReadCore(long offset, Span<byte> destination)
        {
            var count = (int)Math.Max(0, Math.Min(destination.Length, data.Length - offset));
            data.AsSpan((int)Math.Min(offset, data.Length), count).CopyTo(destination);
            return count;
        }

        /// <inheritdoc/>
        private protected override PdfByteLease LeaseCore(long offset, int length) => new(data.AsSpan((int)offset, length));
    }
}
