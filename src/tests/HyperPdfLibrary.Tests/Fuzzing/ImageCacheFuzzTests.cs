// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Render.Managed.Images;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks cache ordering, decode sharing, failures and the lifetime of decoded images.</summary>
public sealed class ImageCacheFuzzTests
{
    /// <summary>Pixel count in a one-pixel gray image.</summary>
    private const int Pixel = 1;

    /// <summary>Maximum time for the synchronous reader to begin its wait.</summary>
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    /// <summary>Revisiting an image changes eviction order; a caller keeps evicted pixels alive.</summary>
    [Test]
    public void EvictionRespectsUseOrder() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, smooth) =>
    {
        var cache = new ImageCache();
        var stream = new PdfStream(new(null), [seed]);
        var rendering = new IccRendering(IccIntent.RelativeColorimetric, smooth);
        var first = new ImageKey(stream, seed, rendering);
        var second = first with { ReductionLevels = seed + 1 };
        var third = first with { ReductionLevels = seed - 1 };
        var held = cache.Acquire(first, seed, static (_, value) => Entry(value))!;
        var another = cache.Acquire(second, seed, static (_, value) => Entry(value))!;
        var last = cache.Acquire(third, seed, static (_, value) => Entry(value))!;
        another.Release();
        cache.Acquire(second, 0, static (_, _) => throw new InvalidOperationException())!.Release();
        cache.Acquire(third, 0, static (_, _) => throw new InvalidOperationException())!.Release();
        cache.Acquire(first, 0, static (_, _) => throw new InvalidOperationException())!.Release();
        cache.Acquire(first, 0, static (_, _) => throw new InvalidOperationException())!.Release();
        var expectedBytes = held.Bytes + last.Bytes;
        cache.Capacity = expectedBytes;
        if (cache.Bytes != expectedBytes || cache.Capacity != expectedBytes || !another.IsDisposed || first.Rendering != rendering)
        {
            return false;
        }

        cache.Capacity = 0;
        if (cache.Count != 0 || held.IsDisposed || last.IsDisposed)
        {
            return false;
        }

        held.Release();
        last.Release();
        var large = cache.Acquire(stream, seed, static (_, value) => Entry(value))!;
        large.Release();
        cache.Close();
        return large.IsDisposed && held.IsDisposed && last.IsDisposed;
    });

    /// <summary>An allocation failure can be retried; a failed decode is cached until a clear and recursive decodes never wait on themselves.</summary>
    /// <param name="cancellationToken">Cancels the asynchronous decode wait.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task FailuresAndRecursion(CancellationToken cancellationToken) => Gen.Byte.SampleAsync(async seed =>
    {
        var cache = new ImageCache();
        var stream = new PdfStream(new(null), [seed]);
        var failed = cache.Acquire(stream, 0, static (_, _) =>
        {
            GC.KeepAlive(new byte[int.MaxValue]);
            return null;
        });
        var recursive = cache.Acquire(stream, cache, static (source, owner) => owner.Acquire(source, 0, static (_, _) => throw new InvalidOperationException()));
        if (failed is not null || recursive is not null || cache.Acquire(stream, 0, static (_, _) => throw new InvalidOperationException()) is not null)
        {
            return false;
        }

        cache.Clear();
        ValueTask<ImageEntry?> nested = default;
        var result = await cache.AcquireAsync(
            stream,
            seed,
            (source, value) =>
            {
                nested = cache.AcquireAsync(source, value, static (_, _) => throw new InvalidOperationException(), cancellationToken);
                return Entry(value);
            },
            cancellationToken);
        var shared = await cache.AcquireAsync(stream, seed, static (_, _) => throw new InvalidOperationException(), cancellationToken);
        var inner = await nested;
        cache.Close();
        result!.Release();
        shared!.Release();
        return inner is null && result == shared && result.IsDisposed;
    });

    /// <summary>Waiters do not own or cancel the leader's decode, including a waiter registered after completion.</summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task WaitersShareCompletion(CancellationToken cancellationToken) => Gen.Byte.SampleAsync(async seed =>
    {
        var cache = new ImageCache();
        var key = new ImageKey(new(new(null), [seed]), 0);
        var started = new TaskCompletionSource<Thread>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(WaitLimit);

        // The thread that begins the decode starts the waiting thread before it ends, so the two never share a thread id.
        // A shared id would make the waiter look like the decoding thread waiting on itself.
        var decode = await Task.Factory.StartNew(
            static state => ((Func<Decode>)state!)(),
            (Func<Decode>)(() => new(
                cache.Begin(key, out _, out _)!,
                Task.Factory.StartNew(
                    static state => ((Func<Reads>)state!)(),
                    (Func<Reads>)(() => ReadWhileDecoding(cache, key, seed, started, timeout.Token)),
                    timeout.Token,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default))),
            cancellationToken,
            TaskCreationOptions.LongRunning | TaskCreationOptions.RunContinuationsAsynchronously,
            TaskScheduler.Default);
        var thread = await started.Task.WaitAsync(timeout.Token);
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(1));
        while ((thread.ThreadState & ThreadState.WaitSleepJoin) == 0 && !decode.Reads.IsCompleted && await timer.WaitForNextTickAsync(timeout.Token))
        {
            // Wait for the synchronous reader to enter its wait before publishing the image.
        }

        var leader = cache.Lead(key, seed, static (_, value) => Entry(value), decode.Pending);
        var reads = await decode.Reads;
        var shared = await reads.Patient;
        await decode.Pending.WaitAsync(cancellationToken);
        await decode.Pending.RegisterWait(cancellationToken);
        cache.Clear();
        shared!.Release();
        reads.Sync!.Release();
        leader!.Release();
        return reads.Cancelled && shared == leader && reads.Sync == leader && leader.IsDisposed;
    });

    /// <summary>Closing during a decode disposes any unpublishable image and rejects the result.</summary>
    [Test]
    public void ClosingRejectsNewImages() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, absent) =>
    {
        var cache = new ImageCache();
        var stream = new PdfStream(new(null), [seed]);
        var made = absent ? null : Entry(seed);
        try
        {
            _ = cache.Acquire(stream, made, (_, value) =>
            {
                cache.Close();
                return value;
            });
            return false;
        }
        catch (ObjectDisposedException)
        {
            return made is null || made.IsDisposed;
        }
    });

    /// <summary>Makes a decoded gray pixel with a known byte count.</summary>
    /// <param name="value">The gray sample.</param>
    /// <returns>The cache entry.</returns>
    private static ImageEntry Entry(byte value) => new(new ManagedRenderImage(Pixel, Pixel, ImagePixelKind.Gray, [value], Pixel), false, false);

    /// <summary>Reads an image another thread is decoding: with a cancelled token, then without a thread, then by waiting.</summary>
    /// <param name="cache">The cache.</param>
    /// <param name="key">The image being decoded.</param>
    /// <param name="seed">The gray sample.</param>
    /// <param name="started">Receives this thread once the asynchronous read is waiting.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>What each read saw.</returns>
    private static Reads ReadWhileDecoding(ImageCache cache, ImageKey key, byte seed, TaskCompletionSource<Thread> started, CancellationToken cancellationToken)
    {
        var cancelled = false;
        try
        {
            _ = cache.Acquire(key, seed, static (_, _) => throw new InvalidOperationException(), new(true));
        }
        catch (OperationCanceledException)
        {
            // Cancelling this read leaves the decode for the other readers.
            cancelled = true;
        }

        var patient = cache.AcquireAsync(key, seed, static (_, _) => throw new InvalidOperationException(), cancellationToken).AsTask();
        started.SetResult(Thread.CurrentThread);
        return new(cancelled, patient, cache.Acquire(key, seed, static (_, _) => throw new InvalidOperationException(), cancellationToken));
    }

    /// <summary>A decode that has begun and the reads made while it runs.</summary>
    /// <param name="Pending">The decode to complete.</param>
    /// <param name="Reads">The reads, which finish after the decode.</param>
    private sealed record Decode(ImageDecode Pending, Task<Reads> Reads);

    /// <summary>What the readers of one decode saw.</summary>
    /// <param name="Cancelled">Whether the read with a cancelled token stopped.</param>
    /// <param name="Patient">The read that waits without a thread.</param>
    /// <param name="Sync">The image the blocking read got.</param>
    private sealed record Reads(bool Cancelled, Task<ImageEntry?> Patient, ImageEntry? Sync);
}
