// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Buffers;
using HyperPdfLibrary.Structure;

namespace HyperPdfLibrary.Objects;

/// <summary>Finds physical object extents in the store's source.</summary>
public static class StoreExtents
{
    /// <summary>
    /// Finds the bytes an object's definition spans in the original file: from its offset to the next object's. A compressed
    /// object spans its object stream.
    /// </summary>
    /// <param name = "self">The owned object-store state.</param>
    /// <param name = "number">The object number.</param>
    /// <param name = "offset">Receives the first byte.</param>
    /// <param name = "length">Receives the number of bytes.</param>
    /// <returns><see langword="false"/> when the object is not in the file.</returns>
    internal static bool TryGetExtent(PdfObjectStore self, int number, out long offset, out long length)
    {
        var table = Volatile.Read(ref self.XrefState);
        offset = StoreRevisions.GetDefinitionOffset(table, number);
        length = 0;
        var fileLength = self.Source.Length;
        if (offset < 0 || offset >= fileLength)
        {
            return false;
        }

        var offsets = SortedOffsets(self, table);

        // Compressed objects share the offset of their container. Skip every occurrence of that offset.
        var next = Array.BinarySearch(offsets, offset + 1);
        var index = next < 0 ? ~next : next;
        var end = index < offsets.Length ? Math.Min(offsets[index], fileLength) : fileLength;
        length = end - offset;
        return true;
    }

    /// <summary>Gets the sorted offsets of every object in the original file.</summary>
    /// <param name = "self">The owned object-store state.</param>
    /// <param name="table">The cross-reference table from which the starting offset was read.</param>
    /// <returns>The offsets.</returns>
    internal static long[] SortedOffsets(PdfObjectStore self, XrefTable table)
    {
        if (Volatile.Read(ref self.SortedOffsetsState) is { } existing && existing.Table == table)
        {
            return existing.Offsets;
        }

        var size = table.Size;
        var offsets = ArrayPool<long>.Shared.Rent(size);
        try
        {
            var count = 0;
            for (var number = 1; number < size; number++)
            {
                var offset = StoreRevisions.GetDefinitionOffset(table, number);
                if (offset < 0)
                {
                    continue;
                }

                offsets[count] = offset;
                count++;
            }

            Array.Sort(offsets, 0, count);
            var sorted = offsets.AsSpan(0, count).ToArray();
            Volatile.Write(ref self.SortedOffsetsState, new(table, sorted));
            return sorted;
        }
        finally
        {
            ArrayPool<long>.Shared.Return(offsets);
        }
    }

    /// <summary>Pairs the sorted offsets with the table that supplied them, so a repair cannot leave stale extents.</summary>
    /// <param name="Table">The source table.</param>
    /// <param name="Offsets">Its sorted physical offsets.</param>
    internal sealed record OffsetIndex(XrefTable Table, long[] Offsets);
}
