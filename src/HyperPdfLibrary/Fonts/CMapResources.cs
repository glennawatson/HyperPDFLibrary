// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using HyperPdfLibrary.Compat;
using HyperPdfLibrary.Filters;
using Microsoft.Win32.SafeHandles;

namespace HyperPdfLibrary.Fonts;

/// <summary>
/// Reads cached CMaps and CID-to-Unicode tables generated on demand. Each resource is a zlib stream; the
/// callers cache what they build, so each resource is read at most once.
/// </summary>
internal static class CMapResources
{
    /// <summary>The longest name looked up; longer names are never predefined CMaps.</summary>
    private const int MaxNameLength = 32;

    /// <summary>Reads a named map from a selected cache directory.</summary>
    /// <param name="directory">The cache root.</param>
    /// <param name="name">The map name without its extension.</param>
    /// <param name="output">Receives the decompressed bytes.</param>
    /// <returns>Whether the named map was found.</returns>
    /// <exception cref="PdfException">The compressed map exceeds the supported buffer length.</exception>
    internal static bool TryRead(string directory, string name, ref PooledBuffer output)
    {
        if (name.Length is 0 or > MaxNameLength || FontDataResources.Locate(directory, "CMaps", $"{name}.bin") is not { } path)
        {
            return false;
        }

        using var handle = File.OpenHandle(path);
        var length = PackedLength(RandomAccess.GetLength(handle));
        var packed = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            ReadAll(handle, packed.AsSpan(0, length));
            _ = ZLibCodec.Decompress(packed.AsSpan(0, length), false, ref output);
            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(packed);
        }
    }

    /// <summary>Checks that the length of a cached file fits in a managed byte array.</summary>
    /// <param name="length">The file length.</param>
    /// <returns>The length to rent.</returns>
    /// <exception cref="PdfException">The file is too large.</exception>
    internal static int PackedLength(long length) => (ulong)length <= (uint)Array.MaxLength ? (int)length : throw new PdfException(PdfError.Format, "The CMap file is too large.");

    /// <summary>Fills a buffer from the start of a file.</summary>
    /// <param name="handle">The file.</param>
    /// <param name="buffer">The buffer; the file holds at least this many bytes.</param>
    /// <exception cref="EndOfStreamException">The file ended early.</exception>
    internal static void ReadAll(SafeFileHandle handle, Span<byte> buffer)
    {
        for (int read = 0, count = 0; read < buffer.Length; read += count)
        {
            count = RandomAccess.Read(handle, buffer[read..], read);
            if (count == 0)
            {
                throw new EndOfStreamException("The font data file ended early.");
            }
        }
    }
}
