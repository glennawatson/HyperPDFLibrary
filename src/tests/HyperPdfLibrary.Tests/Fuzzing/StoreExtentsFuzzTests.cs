// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks physical extents when several objects have the same offset because they share an object stream.</summary>
public sealed class StoreExtentsFuzzTests
{
    /// <summary>The object number that follows the object stream in the file.</summary>
    private const int NextObject = 6;

    /// <summary>The free slot before the next object.</summary>
    private const int FreeSlot = NextObject - 1;

    /// <summary>The first packed object number.</summary>
    private const int FirstChild = 2;

    /// <summary>The compressed children and their container share the complete extent to the next distinct offset.</summary>
    [Test]
    public void CompressedChildrenSpanTheirContainer() =>
        Gen.Select(Gen.Byte, Gen.OneOf(Gen.Const((byte)0), Gen.Byte), Gen.Bool).Sample(static (start, gap, beyond) =>
        {
            var next = start + gap + 1;
            var fileLength = next + 1;
            var xref = new XrefTable();
            xref.Set(1, XrefEntryType.InFile, start, 0);
            for (var number = FirstChild; number < FreeSlot; number++)
            {
                xref.Set(number, XrefEntryType.Compressed, 1, number);
            }

            xref.Set(NextObject, XrefEntryType.InFile, next, 0);
            if (beyond)
            {
                xref.Set(NextObject + 1, XrefEntryType.InFile, fileLength + 1, 0);
            }

            using var store = new PdfObjectStore(new MemoryPdfByteSource(new byte[fileLength]), true, xref);
            for (var number = 1; number < FreeSlot; number++)
            {
                if (!StoreExtents.TryGetExtent(store, number, out var offset, out var length) || offset != start || length != next - start)
                {
                    return false;
                }
            }

            return !StoreExtents.TryGetExtent(store, FreeSlot, out _, out _) && !StoreExtents.TryGetExtent(store, NextObject + 1, out _, out _)
                && StoreExtents.TryGetExtent(store, NextObject, out var last, out var tail) && last == next && tail == 1
                && ReferenceEquals(StoreExtents.SortedOffsets(store, xref), StoreExtents.SortedOffsets(store, xref));
        });
}
