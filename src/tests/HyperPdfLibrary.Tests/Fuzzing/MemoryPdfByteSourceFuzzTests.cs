// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.IO;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the lifetime of file buffers and the bounds of caller-owned memory.</summary>
public sealed class MemoryPdfByteSourceFuzzTests
{
    /// <summary>Only a whole, array-backed region can expose the original array to readers.</summary>
    [Test]
    public void WholeArrayRequiresAllBytes() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            byte[] padded = [0, .. bytes, 0];
            using var manager = new MemoryStreamsFuzzTests.ByteMemory(padded);
            using var managed = new MemoryPdfByteSource(manager.Memory);
            using var whole = new MemoryPdfByteSource(padded.AsMemory());
            using var tail = new MemoryPdfByteSource(padded.AsMemory(1));
            using var head = new MemoryPdfByteSource(padded.AsMemory(0, padded.Length - 1));
            using var window = managed.Lease(1, bytes.Length);
            return whole.WholeArray == padded && managed.WholeArray is null && tail.WholeArray is null && head.WholeArray is null
                && window.Span.SequenceEqual(bytes) && !managed.NeedsPrefetch && managed.PrefetchBudget == 0 && managed.CacheGeneration == 0;
        });

    /// <summary>Short reads release their buffers, and readers reject unsupported lengths before allocating.</summary>
    /// <param name="cancellationToken">Cancels file reads.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task ShortFileRejectsMeasuredLength(CancellationToken cancellationToken) =>
        FuzzInputs.Bytes.SampleAsync(async bytes =>
        {
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            try
            {
                await File.WriteAllBytesAsync(path, bytes, cancellationToken);
                using var handle = File.OpenHandle(path, options: FileOptions.Asynchronous);
                await Assert.That(() => MemoryPdfByteSource.ReadFile(handle, bytes.Length + 1)).Throws<EndOfStreamException>();
                await Assert.That(async () => await MemoryPdfByteSource.ReadFileAsync(handle, bytes.Length + 1, cancellationToken)).Throws<EndOfStreamException>();
                await Assert.That(static () => MemoryPdfByteSource.FileLength((long)Array.MaxLength + 1)).Throws<IOException>();
                await Assert.That(MemoryPdfByteSource.FileLength(Array.MaxLength)).IsEqualTo(Array.MaxLength);
            }
            finally
            {
                File.Delete(path);
            }
        });

    /// <summary>Disposal preserves an outstanding window, but not permission to take another.</summary>
    /// <param name="cancellationToken">Cancels file reads.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task LeaseOutlivesSource(CancellationToken cancellationToken) =>
        FuzzInputs.Bytes.SampleAsync(async bytes =>
        {
            byte[] expected = [.. bytes, 0];
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            try
            {
                await File.WriteAllBytesAsync(path, expected, cancellationToken);
                var source = await MemoryPdfByteSource.ReadFileAsync(path, cancellationToken);
                await Assert.That(() => { using var window = source.Lease(long.MaxValue, 1); }).Throws<ArgumentOutOfRangeException>();
                await Assert.That(WindowSurvives(source, expected)).IsTrue();
                await Assert.That(() => source.Read(0, expected)).Throws<ObjectDisposedException>();
            }
            finally
            {
                File.Delete(path);
            }
        });

    /// <summary>Compares the open window with the original bytes after closing the file source.</summary>
    /// <param name="source">The pooled source, which this method closes.</param>
    /// <param name="expected">The bytes written to the file.</param>
    /// <returns>Whether the lease retained the original data.</returns>
    private static bool WindowSurvives(MemoryPdfByteSource source, byte[] expected)
    {
        using var window = source.Lease(0, expected.Length);
        source.Dispose();
        return source.IsDisposed && window.Span.SequenceEqual(expected);
    }
}
