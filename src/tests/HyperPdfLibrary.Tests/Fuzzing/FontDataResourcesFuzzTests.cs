// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that independent font data requests observe a complete asset once even when another writer publishes first.</summary>
public sealed class FontDataResourcesFuzzTests
{
    /// <summary>The group with an embedded licence.</summary>
    private const string Folder = "CMaps";

    /// <summary>An asset with no upstream notice is never published. A notice already in the cache is preserved.</summary>
    /// <param name="cancellationToken">Cancels file I/O.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task PublicationRequiresNotice(CancellationToken cancellationToken) => Gen.Byte.SampleAsync(async seed =>
    {
        using var cache = new FontDataTestCache();
        var state = new FontDataResourceState();
        var group = $"Local{seed}";
        var folder = Path.Combine(cache.DirectoryPath, group);
        const string asset = "map.bin";
        ValueTask<byte[]> Generate(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<byte[]>([seed]);
        }

        try
        {
            await FontDataResources.EnsureAsync(state, cache.DirectoryPath, group, asset, Generate, cancellationToken);
            return false;
        }
        catch (InvalidOperationException)
        {
            if (state.Generation != 0 || Directory.EnumerateFiles(folder).Any())
            {
                return false;
            }
        }

        var notice = Path.Combine(folder, "LICENSE.txt");
        await File.WriteAllBytesAsync(notice, [seed], cancellationToken);
        await FontDataResources.EnsureAsync(state, cache.DirectoryPath, group, asset, Generate, cancellationToken);
        return state.Generation == 1 && (await File.ReadAllBytesAsync(notice, cancellationToken)) is [var value] && value == seed
            && (await File.ReadAllBytesAsync(Path.Combine(folder, asset), cancellationToken)) is [var item] && item == seed;
    });

    /// <summary>A second request waits for the same write and an existing file is never replaced.</summary>
    /// <param name="cancellationToken">Cancels cache writes and reads.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task ConcurrentRequestsPreserveFirstPublication(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.Bool).SampleAsync(async (value, external) =>
    {
        using var cache = new FontDataTestCache();
        var resources = new PdfFontResources();
        var state = resources.Data;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var name = $"{value:x2}.bin";
        var folder = Path.Combine(cache.DirectoryPath, Folder);
        var final = Path.Combine(folder, name);
        var calls = 0;
        async ValueTask<byte[]> Generate(CancellationToken token)
        {
            _ = Interlocked.Increment(ref calls);
            _ = entered.TrySetResult();
            await resume.Task.WaitAsync(token);
            return [value];
        }

        var first = FontDataResources.EnsureAsync(state, cache.DirectoryPath, Folder, name, Generate, cancellationToken);
        await entered.Task.WaitAsync(cancellationToken);
        var second = FontDataResources.EnsureAsync(state, cache.DirectoryPath, Folder, name, Generate, cancellationToken);
        try
        {
            if (external)
            {
                _ = Directory.CreateDirectory(folder);
                await File.WriteAllBytesAsync(final, [(byte)~value], cancellationToken);
            }
        }
        finally
        {
            _ = resume.TrySetResult();
        }

        await first;
        await second;
        await FontDataResources.EnsureAsync(state, cache.DirectoryPath, Folder, name, Generate, cancellationToken);
        var data = await File.ReadAllBytesAsync(final, cancellationToken);
        return calls == 1 && state.Generation == 1 && data is [var actual] && actual == (external ? (byte)~value : value)
            && File.Exists(Path.Combine(folder, "LICENSE.txt")) && !Directory.EnumerateFiles(folder, "*.tmp").Any() && resources.GetMissing().Length == 0;
    });

    /// <summary>Missing assets in offline mode are remembered without creating directories. Reading a published asset needs no generator.</summary>
    /// <param name="cancellationToken">Cancels cache reads and writes.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task OfflineLookupNeverGenerates(CancellationToken cancellationToken) => Gen.Byte.SampleAsync(async seed =>
    {
        using var cache = new FontDataTestCache();
        var resources = new PdfFontResources(PdfFontDataMode.Offline, null);
        if (resources.GetMissing().Length != 0)
        {
            return false;
        }

        var state = resources.Data;
        var name = $"{seed:x2}.bin";
        foreach (var invalid in new[] { string.Empty, $"a/{name}", $"a\\{name}", $"..{name}", name })
        {
            using var absent = FontDataResources.Open(cache.DirectoryPath, Folder, invalid);
            if (absent is not null)
            {
                return false;
            }
        }

        await FontDataResources.EnsureAsync(state, cache.DirectoryPath, Folder, name, static _ => throw new InvalidOperationException(), cancellationToken);
        var missing = resources.GetMissing();
        if (state.Generation != 0 || Directory.Exists(cache.DirectoryPath) || missing is not [var key] || key != $"{Folder}/{name}")
        {
            return false;
        }

        var folder = Directory.CreateDirectory(Path.Combine(cache.DirectoryPath, Folder));
        var path = Path.Combine(folder.FullName, name);
        await File.WriteAllBytesAsync(path, [seed], cancellationToken);
        await FontDataResources.EnsureAsync(state, cache.DirectoryPath, Folder, name, static _ => throw new InvalidOperationException(), cancellationToken);
        using (var existing = FontDataResources.Open(cache.DirectoryPath, Folder, name))
        {
            if (existing is null)
            {
                return false;
            }
        }

        File.Delete(path);
        await FontDataResources.EnsureAsync(state, cache.DirectoryPath, Folder, name, static _ => throw new InvalidOperationException(), cancellationToken);
        return state.Generation == 1;
    });
}
