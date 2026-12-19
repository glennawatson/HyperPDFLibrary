// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Rendering;

/// <summary>
/// One image decode in progress. The thread that runs the decode completes it; every other thread that needs the same image
/// waits on it, then looks the result up in the <see cref="ImageCache"/>. A waiter that stops waiting leaves the decode alone.
/// </summary>
[DebuggerDisplay("ImageDecode: finished {_finished}")]
internal sealed class ImageDecode
{
    /// <summary>Completed when the decode has finished; published by the first async waiter.</summary>
    private TaskCompletionSource? _completion;

    /// <summary>Whether the decode has finished, whether it produced an image, failed or threw.</summary>
    private int _finished;

    /// <summary>How many threads are blocked in <see cref="Wait"/> right now.</summary>
    private int _blocked;

    /// <summary>Gets how many threads are blocked waiting for the decode, so a test can wait for a reader to begin waiting.</summary>
    internal int Blocked => Volatile.Read(ref _blocked);

    /// <summary>Gets the managed id of the thread running the decode.</summary>
    internal int Owner { get; } = Environment.CurrentManagedThreadId;

    /// <summary>Gets a value indicating whether the calling thread is the one running the decode, so waiting would wait on itself.</summary>
    internal bool IsOwnedByCurrentThread => Owner == Environment.CurrentManagedThreadId;

    /// <summary>Marks the decode as finished and wakes every waiter. Calling it again does nothing.</summary>
    internal void Complete()
    {
        _ = Interlocked.Exchange(ref _finished, 1);
        _ = Volatile.Read(ref _completion)?.TrySetResult();
    }

    /// <summary>Blocks until the decode has finished. The thread is a render thread with nothing else to do.</summary>
    /// <param name="cancellationToken">Stops this wait only.</param>
    /// <exception cref="OperationCanceledException">The token was cancelled while waiting.</exception>
    internal void Wait(CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _blocked);
        try
        {
            SpinWait spinner = default;
            while (Volatile.Read(ref _finished) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                spinner.SpinOnce();
            }
        }
        finally
        {
            _ = Interlocked.Decrement(ref _blocked);
        }
    }

    /// <summary>Waits without holding a thread until the decode has finished.</summary>
    /// <param name="cancellationToken">Stops this wait only.</param>
    /// <returns>A task that completes when the decode has finished.</returns>
    internal Task WaitAsync(CancellationToken cancellationToken) =>
        Volatile.Read(ref _finished) != 0 ? Task.CompletedTask : RegisterWait(cancellationToken);

    /// <summary>Registers a waiter, including when decoding finished between the caller's check and registration.</summary>
    /// <param name="cancellationToken">Stops this wait without cancelling the decode.</param>
    /// <returns>The shared completion or a cancellable wait on it.</returns>
    internal Task RegisterWait(CancellationToken cancellationToken)
    {
        var completion = LazyInitializer.EnsureInitialized(ref _completion, static () => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        if (Volatile.Read(ref _finished) != 0)
        {
            _ = completion.TrySetResult();
        }

        return completion.Task.WaitAsync(cancellationToken);
    }
}
