// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.IO;

namespace HyperPdfLibrary.Text;

/// <summary>A contiguous page buffer that rents on first use and returns its storage when cleared.</summary>
/// <typeparam name="T">The item stored in order.</typeparam>
[DebuggerDisplay("TextBuffer: {Count} items")]
internal record struct TextBuffer<T>
{
    /// <summary>The size to request on first use.</summary>
    private readonly int _initialCapacity;

    /// <summary>The rented storage, or null when empty.</summary>
    private T[]? _items;

    /// <summary>Initializes a new instance of the <see cref="TextBuffer{T}"/> struct.</summary>
    /// <param name="initialCapacity">The size to request on first use.</param>
    internal TextBuffer(int initialCapacity) => _initialCapacity = initialCapacity;

    /// <summary>Gets the number of items written.</summary>
    internal int Count { get; private set; }

    /// <summary>Gets the item at an index.</summary>
    /// <param name="index">The index among written items.</param>
    internal T this[int index] => AsSpan()[index];

    /// <summary>Gets the written items until the buffer grows or is cleared.</summary>
    /// <returns>The writable items.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<T> AsSpan() => _items.AsSpan(0, Count);

    /// <summary>Adds one item.</summary>
    /// <param name="item">The item to store.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Add(T item)
    {
        var index = Count;
        var items = _items;
        if (items is null || index == items.Length)
        {
            items = Grow(checked(index + 1));
        }

        items[index] = item;
        Count = index + 1;
    }

    /// <summary>Reserves space for items that the caller must fill.</summary>
    /// <param name="length">The items to add.</param>
    /// <returns>The new writable space.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<T> Append(int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (length == 0)
        {
            return [];
        }

        var start = Count;
        var needed = checked(start + length);
        var items = _items;
        if (items is null || needed > items.Length)
        {
            items = Grow(needed);
        }

        Count = needed;
        return items.AsSpan(start, length);
    }

    /// <summary>Returns the array and clears any references the page stored.</summary>
    internal void Clear()
    {
        PooledArrays.Return(ref _items, Count, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        Count = 0;
    }

    /// <summary>Rents enough space for the new count.</summary>
    /// <param name="needed">The total item count.</param>
    /// <returns>The rented array.</returns>
    private T[] Grow(int needed)
    {
        var larger = ArrayPool<T>.Shared.Rent(Math.Max(_initialCapacity, needed));
        AsSpan().CopyTo(larger);
        PooledArrays.Return(ref _items, Count, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        _items = larger;
        return larger;
    }
}
