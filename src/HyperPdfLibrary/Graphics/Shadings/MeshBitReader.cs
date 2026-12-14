// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace HyperPdfLibrary.Graphics.Shadings;

/// <summary>Reads big-endian bit fields of up to 32 bits from mesh shading data.</summary>
internal ref struct MeshBitReader
{
    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The most bits one read returns.</summary>
    private const int MaxBits = 32;

    /// <summary>The data.</summary>
    private readonly ReadOnlySpan<byte> _data;

    /// <summary>The position of the next bit.</summary>
    private long _position;

    /// <summary>Initializes a new instance of the <see cref="MeshBitReader"/> struct.</summary>
    /// <param name="data">The data.</param>
    internal MeshBitReader(ReadOnlySpan<byte> data) => _data = data;

    /// <summary>Gets the bits left.</summary>
    internal readonly long Remaining => ((long)_data.Length * ByteBits) - _position;

    /// <summary>Reads a field.</summary>
    /// <param name="bits">The width, from 0 to 32.</param>
    /// <returns>The value; bits past the end read as zero.</returns>
    internal uint Read(int bits)
    {
        if (bits is <= 0 or > MaxBits)
        {
            return 0;
        }

        // The field lies within the eight bytes that start at its first byte, because it begins at most seven bits in and is at most 32 bits long.
        var index = (int)Math.Min(_position >> 3, _data.Length);
        var tail = _data[index..];
        var window = tail.Length >= sizeof(ulong) ? BinaryPrimitives.ReadUInt64BigEndian(tail) : Window(tail);
        var shift = (sizeof(ulong) * ByteBits) - (int)(_position & (ByteBits - 1)) - bits;
        _position += bits;
        return (uint)((window >> shift) & ((1UL << bits) - 1));
    }

    /// <summary>Skips bits.</summary>
    /// <param name="bits">The bits to skip.</param>
    internal void Skip(long bits) => _position += bits;

    /// <summary>Skips to the next byte boundary.</summary>
    internal void Align() => _position = (_position + ByteBits - 1) / ByteBits * ByteBits;

    /// <summary>Gets eight bytes starting at an index near the end of the data, reading zeros past it.</summary>
    /// <param name="tail">The available bytes from the first byte of the field.</param>
    /// <returns>The bytes, first byte most significant.</returns>
    private static ulong Window(ReadOnlySpan<byte> tail)
    {
        ulong window = 0;
        for (var i = 0; i < sizeof(ulong); i++)
        {
            window = (window << ByteBits) | (i < tail.Length ? tail[i] : 0UL);
        }

        return window;
    }
}
