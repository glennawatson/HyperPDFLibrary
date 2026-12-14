// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.MemoryMappedFiles;
using CsCheck;
using HyperPdfLibrary.IO;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the file readers against the bytes stored on disk.</summary>
public sealed class PdfByteSourcesFuzzTests
{
    /// <summary>The number of sets of files to read with each source kind.</summary>
    private const int FileSamples = 8;

    /// <summary>Each kind reads the same bytes from the path, synchronously or asynchronously.</summary>
    /// <param name="cancellationToken">Cancels the file operations.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task AllKindsPreserveBytes(CancellationToken cancellationToken) =>
        FuzzInputs.Bytes.SampleAsync(
            async bytes =>
            {
                byte[] expected = [.. bytes, 0];
                var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
                try
                {
                    await File.WriteAllBytesAsync(path, expected, cancellationToken);
                    foreach (var kind in Enum.GetValues<PdfSourceKind>())
                    {
                        using var sync = PdfByteSources.Open(path, kind, 0);
                        using var asyncSource = await PdfByteSources.OpenAsync(path, kind, 0, cancellationToken);
                        await CheckAsync(sync, expected, cancellationToken);
                        await CheckAsync(asyncSource, expected, cancellationToken);
                    }

                    using var stream = StreamPdfByteSource.Open(path);
                    using var handle = File.OpenHandle(path);
                    using var handleSource = new StreamPdfByteSource(handle, StreamPdfByteSource.DefaultCacheBytes, false);
                    await CheckAsync(stream, expected, cancellationToken);
                    await CheckAsync(handleSource, expected, cancellationToken);
                }
                finally
                {
                    File.Delete(path);
                }
            },
            iter: FileSamples);

    /// <summary>Empty files use the stream fallback, while an explicitly requested mapping rejects them.</summary>
    /// <param name="cancellationToken">Cancels the open.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task EmptyFilesAndInvalidBudgets(CancellationToken cancellationToken) =>
        Gen.Byte.SampleAsync(
            async cache =>
            {
                var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
                try
                {
                    await File.WriteAllBytesAsync(path, [], cancellationToken);
                    using var automatic = await PdfByteSources.OpenAsync(path, PdfSourceKind.Automatic, cache, cancellationToken);
                    await Assert.That(automatic.Length == 0 && automatic is StreamPdfByteSource).IsTrue();
                    await Assert.That(() => MappedPdfByteSource.Open(path)).Throws<IOException>();
                    await Assert.That(() => PdfByteSources.Open(path, PdfSourceKind.Automatic, -1)).Throws<ArgumentOutOfRangeException>();
                    await Assert.That(() => StreamPdfByteSource.Open(path, -1)).Throws<ArgumentOutOfRangeException>();
                    await Assert.That(() => StreamPdfByteSource.OpenAsynchronous(path, -1)).Throws<ArgumentOutOfRangeException>();
                }
                finally
                {
                    File.Delete(path);
                }
            },
            iter: FileSamples);

    /// <summary>View construction takes ownership even when a requested view has an invalid length.</summary>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task InvalidViewClosesMapping() =>
        Gen.Byte.SampleAsync(
            static async size =>
            {
                using var map = MemoryMappedFile.CreateNew(null, size + 1);
                var handle = map.SafeMemoryMappedFileHandle;
                await Assert.That(() => MappedPdfByteSource.OpenView(map, -1)).Throws<ArgumentOutOfRangeException>();
                await Assert.That(handle.IsClosed).IsTrue();
            },
            iter: FileSamples);

    /// <summary>Only unsupported mappings, file errors and denied access trigger the stream fallback.</summary>
    /// <param name="cancellationToken">Cancels writing the input.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task MappingFallbackLeavesHandleOpen(CancellationToken cancellationToken) =>
        FuzzInputs.Bytes.SampleAsync(
            async bytes =>
            {
                var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
                try
                {
                    byte[] expected = [.. bytes, 0];
                    await File.WriteAllBytesAsync(path, expected, cancellationToken);
                    using var handle = File.OpenHandle(path);
                    await Assert.That(PdfByteSources.TryMap(handle, false, static _ => throw new InvalidOperationException())).IsNull();
                    await Assert.That(PdfByteSources.TryMap(handle, true, static _ => throw new IOException())).IsNull();
                    await Assert.That(PdfByteSources.TryMap(handle, true, static _ => throw new UnauthorizedAccessException())).IsNull();
                    await Assert.That(PdfByteSources.TryMap(handle, true, static _ => throw new NotSupportedException())).IsNull();
                    await Assert.That(RandomAccess.GetLength(handle)).IsEqualTo((long)expected.Length);
                }
                finally
                {
                    File.Delete(path);
                }
            },
            iter: FileSamples);

    /// <summary>Checks both read APIs and a window, including truncation of a read at EOF.</summary>
    /// <param name="source">The source under test.</param>
    /// <param name="expected">The original bytes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The verification task.</returns>
    private static async Task CheckAsync(PdfByteSource source, byte[] expected, CancellationToken cancellationToken)
    {
        var buffer = new byte[expected.Length + 1];
        await source.PrefetchAsync(0, buffer.Length, cancellationToken);
        var read = await source.ReadAsync(0, buffer, cancellationToken);
        await Assert.That(read == expected.Length && buffer.AsSpan(0, read).SequenceEqual(expected)).IsTrue();
        await Assert.That(source.Read(0, buffer)).IsEqualTo(read);
        await Assert.That(source.Read(source.Length, buffer)).IsEqualTo(0);
        await Assert.That(source.Read(0, Span<byte>.Empty)).IsEqualTo(0);
        await Assert.That(source.ByteAt(-1)).IsEqualTo(-1);
        await Assert.That(source.ByteAt(source.Length)).IsEqualTo(-1);
        await Assert.That(WindowMatches(source, expected)).IsTrue();
        var cancelled = new CancellationToken(true);
        await Assert.That(async () => await source.PrefetchAsync(0, 1, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(async () => await source.ReadAsync(0, buffer, cancelled)).Throws<OperationCanceledException>();
    }

    /// <summary>Compares the leased bytes before releasing the window.</summary>
    /// <param name="source">The open source.</param>
    /// <param name="expected">The file contents.</param>
    /// <returns>Whether the two sequences match.</returns>
    private static bool WindowMatches(PdfByteSource source, byte[] expected)
    {
        using var window = source.Lease(0, expected.Length);
        return window.Span.SequenceEqual(expected);
    }
}
