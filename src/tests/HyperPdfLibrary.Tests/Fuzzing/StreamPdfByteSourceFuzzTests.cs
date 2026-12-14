// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.IO;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks page selection, direct reads, eviction and short reads independently of PDF parsing.</summary>
public sealed class StreamPdfByteSourceFuzzTests
{
    /// <summary>The page count needed for a read to bypass a cold cache.</summary>
    private const int DirectPages = 4;

    /// <summary>More pages than one asynchronous batch can fetch.</summary>
    private const int Pages = 19;

    /// <summary>The maximum wait for a cache miss to enter its read.</summary>
    private static readonly TimeSpan WaitBudget = TimeSpan.FromMinutes(1);

    /// <summary>The interval at which a competing reader checks whether a slot was evicted.</summary>
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(1);

    /// <summary>Reads match the file before, during and after prefetch, including reads spanning batch boundaries.</summary>
    /// <param name="cancellationToken">Cancels reads.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task PrefetchAndDirectReadAgree(CancellationToken cancellationToken) =>
        Gen.Byte.SampleAsync(
            async value =>
            {
                var page = StreamPdfByteSource.PageSize;
                var bytes = new byte[(page * Pages) + 1];
                for (var i = 0; i < bytes.Length; i += page)
                {
                    bytes.AsSpan(i, Math.Min(page, bytes.Length - i)).Fill((byte)(value ^ (i / page)));
                }

                await using var stream = new MemoryStream(bytes);
                using var source = new StreamPdfByteSource(stream);
                var block = new byte[DirectPages * page];
                await Assert.That(source.Read(1, block) == block.Length && block.AsSpan().SequenceEqual(bytes.AsSpan(1, block.Length))).IsTrue();
                var read = await source.ReadAsync(1, block, cancellationToken);
                await Assert.That(read == block.Length && block.AsSpan().SequenceEqual(bytes.AsSpan(1, block.Length))).IsTrue();
                await source.PrefetchAsync(page, 1, cancellationToken);
                await source.PrefetchAsync(0, block.Length, cancellationToken);
                await Assert.That(source.Read(0, block) == block.Length && block.AsSpan().SequenceEqual(bytes.AsSpan(0, block.Length))).IsTrue();
                await source.PrefetchAsync(1, long.MaxValue, cancellationToken);
                await Assert.That(source.NeedsPrefetch).IsFalse();
                read = await source.ReadAsync(0, block, cancellationToken);
                await Assert.That(read == block.Length && block.AsSpan().SequenceEqual(bytes.AsSpan(0, block.Length))).IsTrue();
                await source.PrefetchAsync(long.MaxValue, long.MaxValue, cancellationToken);
                await Assert.That(await source.ReadAsync(long.MaxValue, block, cancellationToken)).IsEqualTo(0);
                await Assert.That(await source.ReadAsync(0, Memory<byte>.Empty, cancellationToken)).IsEqualTo(0);
            },
            iter: DirectPages);

    /// <summary>A limited cache drops the least recently touched slot and can return its tables to the host.</summary>
    /// <param name="cancellationToken">Cancels prefetch.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task LeastRecentlyUsedPagesAreEvicted(CancellationToken cancellationToken) =>
        Gen.Byte.SampleAsync(async value =>
        {
            const int slots = 2;
            var page = StreamPdfByteSource.PageSize;
            var bytes = new byte[(page * slots) + 1];
            bytes[^1] = value;
            var pools = new ScratchPools();
            var pool = pools.Slots<StreamPageCache>();
            var tables = StreamPageCache.Rent(slots, pool);
            StreamPageCache.Return(tables, pool);
            await using var stream = new MemoryStream(bytes);
            using (var source = new StreamPdfByteSource(stream, page * slots, true, pools))
            {
                await source.PrefetchAsync(0, bytes.Length, cancellationToken);
                await Assert.That(source.ByteAt(0)).IsEqualTo(0);
                await Assert.That(source.ByteAt(bytes.Length - 1)).IsEqualTo((int)value);
                await Assert.That(tables.Slots.ContainsKey(0) && !tables.Slots.ContainsKey(1)).IsTrue();
                await source.PrefetchAsync(page, 1, cancellationToken);
                await Assert.That(source.CacheGeneration).IsEqualTo((long)slots);
                await Assert.That(source.CachePages == slots && source.PrefetchBudget == page && source.NeedsPrefetch).IsTrue();
            }

            await Assert.That(stream.CanRead).IsFalse();
            await Assert.That(pool.Take()).IsSameReferenceAs(tables);
            pools.Close();
        });

    /// <summary>A file that has become shorter yields short reads and zero-filled lease tails.</summary>
    /// <param name="cancellationToken">Cancels the asynchronous read.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task TruncatedHandleYieldsShortRead(CancellationToken cancellationToken) =>
        Gen.Byte.SampleAsync(
            async value =>
            {
                var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
                try
                {
                    var large = new byte[DirectPages * StreamPdfByteSource.PageSize];
                    using var handle = File.OpenHandle(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.ReadWrite, FileOptions.Asynchronous);
                    RandomAccess.SetLength(handle, large.Length);
                    await RandomAccess.WriteAsync(handle, new byte[] { value }, 0, cancellationToken);
                    using var source = new StreamPdfByteSource(handle, 1, false);
                    RandomAccess.SetLength(handle, 1);
                    await Assert.That(source.Read(0, large)).IsEqualTo(1);
                    await Assert.That(await source.ReadAsync(0, large, cancellationToken)).IsEqualTo(1);
                    await source.PrefetchAsync(1, StreamPdfByteSource.PageSize, cancellationToken);
                    await Assert.That(source.ByteAt(1)).IsEqualTo(-1);
                    await Assert.That(FirstAndPaddingMatch(source, value)).IsTrue();
                }
                finally
                {
                    File.Delete(path);
                }
            },
            iter: DirectPages);

    /// <summary>Disposal wakes both kinds of waiter even when the caller still owns an active stream read.</summary>
    /// <param name="cancellationToken">Cancels the sampling task.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task ClosingWhileStreamIsBusy(CancellationToken cancellationToken) =>
        Gen.Byte.SampleAsync(
            async value =>
            {
                using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                budget.CancelAfter(WaitBudget);
                var page = StreamPdfByteSource.PageSize;
                var bytes = new byte[page + 1];
                bytes[^1] = value;
                await using var stream = new HeldStream(bytes);
                using var source = new StreamPdfByteSource(stream, 1, false);
                await Assert.That(source.ByteAt(0)).IsEqualTo(0);
                var active = source.PrefetchAsync(page, 1, budget.Token).AsTask();
                try
                {
                    await stream.Reading.Task.WaitAsync(budget.Token);
                    var waiting = source.PrefetchAsync(page, 1, budget.Token).AsTask();

                    // This read blocks its thread until disposal, so it gets one of its own rather than a pool thread.
                    var synchronous = Task.Factory.StartNew(
                        static state => ((Func<int>)state!)(),
                        (Func<int>)(() => source.ByteAt(page)),
                        budget.Token,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default);
                    using var timer = new PeriodicTimer(Poll);
                    while (source.CacheGeneration == 0)
                    {
                        _ = await timer.WaitForNextTickAsync(budget.Token);
                    }

                    await Task.Run(source.Dispose, budget.Token);
                    await Assert.That(async () => await synchronous.WaitAsync(budget.Token)).Throws<ObjectDisposedException>();
                    await Assert.That(async () => await waiting.WaitAsync(budget.Token)).Throws<ObjectDisposedException>();
                    await Assert.That(() => source.Lease(0, 1).Dispose()).Throws<ObjectDisposedException>();
                }
                finally
                {
                    _ = stream.Release.TrySetResult();
                    await active.WaitAsync(budget.Token);
                }
            },
            iter: DirectPages);

    /// <summary>Read and seek are both required, and disposal is idempotent.</summary>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task UnreadableAndUnseekableStreamsAreRefused() =>
        Gen.Byte.SampleAsync(static async value =>
        {
            await using var stream = new HeldStream([value]) { Seekable = false };
            await Assert.That(() => new StreamPdfByteSource(stream)).Throws<ArgumentException>();
            await using var closed = new MemoryStream();
            await closed.DisposeAsync();
            await Assert.That(() => new StreamPdfByteSource(closed)).Throws<ArgumentException>();
        });

    /// <summary>Checks that a shortened page never exposes old pool contents.</summary>
    /// <param name="source">The source that still knows the original length.</param>
    /// <param name="value">The only remaining file byte.</param>
    /// <returns>Whether the missing suffix contains zeros.</returns>
    private static bool FirstAndPaddingMatch(StreamPdfByteSource source, byte value)
    {
        using var window = source.Lease(0, StreamPdfByteSource.PageSize);
        return window.Span[0] == value && !window.Span[1..].ContainsAnyExcept((byte)0);
    }

    /// <summary>A seekable stream whose asynchronous read waits for an explicit release.</summary>
    /// <param name="bytes">The file contents.</param>
    private sealed class HeldStream(byte[] bytes) : MemoryStream(bytes)
    {
        /// <inheritdoc/>
        public override bool CanSeek => Seekable;

        /// <summary>Gets whether seeking is supported.</summary>
        internal bool Seekable { get; init; } = true;

        /// <summary>Gets the signal that a read has reached the input.</summary>
        internal TaskCompletionSource Reading { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the signal that permits the read to finish.</summary>
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            _ = Reading.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return await base.ReadAsync(buffer, cancellationToken);
        }
    }
}
