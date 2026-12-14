// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks cached map names, compressed file lengths and exact-length reads.</summary>
public sealed class CMapResourcesFuzzTests
{
    /// <summary>Reading a cached zlib resource appends its uncompressed content and rejects truncated reads.</summary>
    /// <param name="cancellationToken">Cancels cache writes.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task PackedMapsAppendToTheDestination(CancellationToken cancellationToken) => FuzzInputs.Bytes.SampleAsync(async bytes =>
    {
        using var cache = new FontDataTestCache();
        var folder = Directory.CreateDirectory(Path.Combine(cache.DirectoryPath, "CMaps"));
        const string name = "Sample";
        var path = Path.Combine(folder.FullName, $"{name}.bin");
        await using var packed = new MemoryStream();
        await using (var zlib = new ZLibStream(packed, CompressionLevel.Fastest, true))
        {
            await zlib.WriteAsync(bytes, cancellationToken);
        }

        await File.WriteAllBytesAsync(path, packed.ToArray(), cancellationToken);
        using var handle = File.OpenHandle(path);
        var output = new PooledBuffer(0);
        try
        {
            if (!CMapResources.TryRead(cache.DirectoryPath, name, ref output) || !output.WrittenSpan.SequenceEqual(bytes)
                || !CMapResources.TryRead(cache.DirectoryPath, name, ref output) || !output.WrittenSpan[bytes.Length..].SequenceEqual(bytes)
                || CMapResources.TryRead(cache.DirectoryPath, string.Empty, ref output) || CMapResources.TryRead(cache.DirectoryPath, new('a', byte.MaxValue), ref output)
                || CMapResources.TryRead(cache.DirectoryPath, "Missing", ref output))
            {
                return false;
            }

            try
            {
                CMapResources.ReadAll(handle, new byte[packed.Length + 1]);
                return false;
            }
            catch (EndOfStreamException)
            {
                return CMapResources.PackedLength(bytes.Length) == bytes.Length && CMapResources.PackedLength(Array.MaxLength) == Array.MaxLength
                    && FuzzInputs.RejectsFormat(() => CMapResources.PackedLength((long)Array.MaxLength + bytes.Length + 1));
            }
        }
        finally
        {
            output.Dispose();
        }
    });
}
