// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperCodecs.Compression;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Filters;

/// <summary>
/// A growable byte buffer rented from the shared pool. Decoding reuses pooled arrays, so a steady stream of decodes does
/// not allocate. Dispose returns the array.
/// </summary>
[DebuggerDisplay("PooledBuffer: {Length} bytes")]
public ref struct PooledBuffer : ILzwDecodeBuffer
{
    /// <summary>The smallest array rented.</summary>
    private const int MinimumCapacity = 256;

    /// <summary>The factor the capacity grows by.</summary>
    private const int GrowthFactor = 2;

    /// <summary>The rented array.</summary>
    private byte[]? _array;

    /// <summary>Initializes a new instance of the <see cref="PooledBuffer"/> struct.</summary>
    /// <param name="capacity">The initial capacity.</param>
    public PooledBuffer(int capacity) => _array = ArrayPool<byte>.Shared.Rent(Math.Max(capacity, MinimumCapacity));

    /// <summary>Gets or sets the number of bytes written.</summary>
    public int Length { get; set; }

    /// <summary>Gets the bytes written.</summary>
    public readonly ReadOnlySpan<byte> WrittenSpan => _array is null ? [] : _array.AsSpan(0, Length);

    /// <summary>Gets the rented array, which may be longer than <see cref="Length"/>.</summary>
    internal readonly byte[]? Array => _array;

    /// <summary>Gets the written bytes as memory, for APIs that keep a reference while they work; valid until the buffer is disposed.</summary>
    internal readonly ReadOnlyMemory<byte> WrittenMemory => _array is null ? ReadOnlyMemory<byte>.Empty : _array.AsMemory(0, Length);

    /// <summary>Gets or sets the output bound and the error to report when it is exceeded.</summary>
    internal DecodeLimit Limit { readonly get; set; }

    /// <summary>Gets or sets the logical output bound independently of the rented array's capacity. A nonzero setting is strict.</summary>
    internal int MaximumLength
    {
        readonly get => Limit.Length;
        set => Limit = new(value, value != 0);
    }

    /// <summary>Gets space to write at least a number of bytes.</summary>
    /// <param name="sizeHint">The bytes needed.</param>
    /// <returns>The free space after the written bytes.</returns>
    /// <exception cref="InvalidDataException">The data would be larger than the supported limit.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<byte> GetSpan(int sizeHint = 0)
    {
        var array = Prepare(sizeHint);
        return array.AsSpan(Length, Math.Min(array.Length - Length, MaximumLength - Length));
    }

    /// <summary>Gets memory to write at least a number of bytes.</summary>
    /// <param name="sizeHint">The bytes needed; zero asks for any free space.</param>
    /// <returns>The free space after the written bytes.</returns>
    /// <exception cref="InvalidDataException">The data would be larger than the supported limit.</exception>
    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        var array = Prepare(sizeHint);
        return array.AsMemory(Length, Math.Min(array.Length - Length, MaximumLength - Length));
    }

    /// <summary>Records bytes written into the span from <see cref="GetSpan"/>.</summary>
    /// <param name="count">The number of bytes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Advance(int count)
    {
        CheckRoom(count);
        Length += count;
    }

    /// <summary>Appends bytes.</summary>
    /// <param name="bytes">The bytes.</param>
    public void Write(scoped ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return;
        }

        bytes.CopyTo(GetSpan(bytes.Length));
        Length += bytes.Length;
    }

    /// <summary>Appends one byte.</summary>
    /// <param name="value">The byte.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WriteByte(byte value)
    {
        CheckRoom(1);
        if (_array is null || Length == _array.Length)
        {
            Grow(1);
        }

        Required.Value(_array)[Length] = value;
        Length++;
    }

    /// <summary>Copies the written bytes into a new array of exactly their length.</summary>
    /// <returns>The array.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly byte[] ToArray() => WrittenSpan.ToArray();

    /// <summary>Swaps contents with another buffer.</summary>
    /// <param name="other">The other buffer.</param>
    public void Swap(ref PooledBuffer other)
    {
        var array = _array;
        _array = other._array;
        other._array = array;
        var length = Length;
        Length = other.Length;
        other.Length = length;
    }

    /// <summary>Returns the array to the pool.</summary>
    public void Dispose()
    {
        var array = _array;
        _array = null;
        Length = 0;
        if (array is not null)
        {
            ArrayPool<byte>.Shared.Return(array);
        }
    }

    /// <summary>Hands the rented array to the caller, who must return it to <see cref="ArrayPool{T}.Shared"/>; the buffer is empty afterwards.</summary>
    /// <param name="length">Receives the number of bytes written.</param>
    /// <returns>The array, or <see langword="null"/> when nothing was ever rented.</returns>
    internal byte[]? TakeArray(out int length)
    {
        var array = _array;
        length = Length;
        _array = null;
        Length = 0;
        return array;
    }

    /// <summary>Throws the domain error for bounded stream decoding or the general-purpose buffer error.</summary>
    /// <exception cref="PdfException">Stream decoding exceeds its configured byte bound.</exception>
    /// <exception cref="InvalidDataException">A general-purpose buffer exceeds the supported byte bound.</exception>
    internal readonly void ThrowSizeLimit()
    {
        if (Limit.Configured)
        {
            throw new PdfException("A stream exceeds the maximum decompressed byte count.");
        }

        throw new InvalidDataException("The decoded data is larger than the supported limit.");
    }

    /// <summary>
    /// Makes room for bytes a decoder knows it is about to write, in one rental. Without it a large output climbs from the
    /// smallest array by doubling, renting and copying at every step. The room is cut to the output bound, so a hint that
    /// is too large is never an error.
    /// </summary>
    /// <param name="count">The bytes expected.</param>
    internal void Reserve(int count)
    {
        var room = Math.Min(count, MaximumLength - Length);
        if (room > 0 && (_array is null || _array.Length - Length < room))
        {
            Grow(room);
        }
    }

    /// <summary>Makes sure the rented array has free space for a write.</summary>
    /// <param name="sizeHint">The bytes needed; zero means at least one, as <see cref="IBufferWriter{T}"/> requires.</param>
    /// <returns>The rented array.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private byte[] Prepare(int sizeHint)
    {
        var needed = Math.Max(sizeHint, 1);
        CheckRoom(needed);
        if (_array is null || _array.Length - Length < needed)
        {
            Grow(needed);
        }

        return Required.Value(_array);
    }

    /// <summary>Rents a larger array and copies the written bytes into it.</summary>
    /// <param name="sizeHint">The free space needed.</param>
    /// <exception cref="InvalidDataException">The data would be larger than the supported limit.</exception>
    private void Grow(int sizeHint)
    {
        var required = (long)Length + Math.Max(sizeHint, 1);
        var doubled = (long)(_array?.Length ?? 0) * GrowthFactor;
        var capacity = (int)Math.Min(MaximumLength, Math.Max(required, Math.Max(MinimumCapacity, doubled)));
        var larger = ArrayPool<byte>.Shared.Rent(capacity);
        if (_array is not null)
        {
            _array.AsSpan(0, Length).CopyTo(larger);
            ArrayPool<byte>.Shared.Return(_array);
        }

        _array = larger;
    }

    /// <summary>Rejects a write before a pool rental or a write into unused pool capacity.</summary>
    /// <param name="count">The bytes requested.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly void CheckRoom(int count)
    {
        if ((ulong)(uint)Length + (uint)count > (uint)MaximumLength)
        {
            ThrowSizeLimit();
        }
    }
}
