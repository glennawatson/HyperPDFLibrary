// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>The fields of a linearization hint stream (ISO 32000-2 Annex F), written independently of the reader under test.</summary>
internal sealed record LinearizationHintTable
{
    /// <summary>The bytes of the page offset header.</summary>
    private const int PageHeaderLength = 36;

    /// <summary>The bytes of the shared object header.</summary>
    private const int SharedHeaderLength = 24;

    /// <summary>The bits in one byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bytes of one group signature.</summary>
    private const int SignatureBytes = 16;

    /// <summary>The byte offset of the content offset width.</summary>
    private const int ContentOffsetBitsAt = 20;

    /// <summary>The byte offset of the content length width.</summary>
    private const int ContentLengthBitsAt = 26;

    /// <summary>The byte offset of the shared count width.</summary>
    private const int SharedCountBitsAt = 28;

    /// <summary>The byte offset of the shared identifier width.</summary>
    private const int SharedIdBitsAt = 30;

    /// <summary>The byte offset of the shared numerator width.</summary>
    private const int NumeratorBitsAt = 32;

    /// <summary>The byte offset of the object delta width.</summary>
    private const int ObjectBitsAt = 8;

    /// <summary>The byte offset of the least page length.</summary>
    private const int LeastLengthAt = 10;

    /// <summary>The byte offset of the page length delta width.</summary>
    private const int LengthBitsAt = 14;

    /// <summary>The byte offset of the group count width in the shared header.</summary>
    private const int GroupCountBitsAt = 16;

    /// <summary>The byte offset of the least group length in the shared header.</summary>
    private const int LeastGroupAt = 18;

    /// <summary>The byte offset of the group length width in the shared header.</summary>
    private const int GroupLengthBitsAt = 22;

    /// <summary>The byte offset of the second 32-bit field.</summary>
    private const int SecondAt = 4;

    /// <summary>The byte offset of the third 32-bit field.</summary>
    private const int ThirdAt = 8;

    /// <summary>The byte offset of the fourth 32-bit field.</summary>
    private const int FourthAt = 12;

    /// <summary>Gets the least objects on a page.</summary>
    internal uint LeastObjects { get; init; }

    /// <summary>Gets the first page object's position without the hint stream.</summary>
    internal uint FirstObjectLocation { get; init; }

    /// <summary>Gets the width of the object count deltas.</summary>
    internal int DeltaObjectBits { get; init; }

    /// <summary>Gets the least page length.</summary>
    internal uint LeastPageLength { get; init; }

    /// <summary>Gets the width of the page length deltas.</summary>
    internal int DeltaPageLengthBits { get; init; }

    /// <summary>Gets the width of the content offset deltas.</summary>
    internal int ContentOffsetBits { get; init; }

    /// <summary>Gets the width of the content length deltas.</summary>
    internal int ContentLengthBits { get; init; }

    /// <summary>Gets whether the content offset and length rows are written after the header promises them.</summary>
    internal bool ContentRows { get; init; } = true;

    /// <summary>Gets the width of the per-page shared counts.</summary>
    internal int SharedCountBits { get; init; }

    /// <summary>Gets the width of the shared identifiers.</summary>
    internal int SharedIdBits { get; init; }

    /// <summary>Gets the width of the shared numerators.</summary>
    internal int NumeratorBits { get; init; }

    /// <summary>Gets the object count deltas.</summary>
    internal uint[] ObjectDeltas { get; init; } = [];

    /// <summary>Gets the page length deltas.</summary>
    internal uint[] LengthDeltas { get; init; } = [];

    /// <summary>Gets the per-page shared counts.</summary>
    internal uint[] SharedCounts { get; init; } = [];

    /// <summary>Gets the shared identifiers.</summary>
    internal uint[] Identifiers { get; init; } = [];

    /// <summary>Gets the first object of the second shared section.</summary>
    internal uint FirstObjectNumber { get; init; }

    /// <summary>Gets the position of the second shared section without the hint stream.</summary>
    internal uint FirstObjectOffset { get; init; }

    /// <summary>Gets the groups belonging to the first page.</summary>
    internal uint FirstPageObjects { get; init; }

    /// <summary>Gets the total shared groups.</summary>
    internal uint TotalObjects { get; init; }

    /// <summary>Gets the width of the group object count deltas.</summary>
    internal int GroupCountBits { get; init; }

    /// <summary>Gets the least group length.</summary>
    internal uint LeastGroupLength { get; init; }

    /// <summary>Gets the width of the group length deltas.</summary>
    internal int GroupLengthBits { get; init; }

    /// <summary>Gets the group length deltas.</summary>
    internal uint[] GroupDeltas { get; init; } = [];

    /// <summary>Gets whether each group has a signature.</summary>
    internal bool[] Signed { get; init; } = [];

    /// <summary>Gets the group object count deltas.</summary>
    internal uint[] GroupCounts { get; init; } = [];

    /// <summary>Gets the four outline fields, when the stream has an outline table.</summary>
    internal uint[]? Outline { get; init; }

    /// <summary>Writes the stream.</summary>
    /// <returns>The bytes and the offsets of the shared and outline tables.</returns>
    internal Written Write()
    {
        var page = new BitWriter(PageHeaderLength);
        page.Append(ObjectDeltas, DeltaObjectBits);
        page.Append(LengthDeltas, DeltaPageLengthBits);
        page.Append(SharedCounts, SharedCountBits);
        page.Append(Identifiers, SharedIdBits);
        page.Append(new uint[Identifiers.Length], NumeratorBits);
        var rows = ContentRows ? ObjectDeltas.Length : 0;
        page.Append(new uint[rows], ContentOffsetBits);
        page.Append(new uint[rows], ContentLengthBits);
        WritePageHeader(page.Bytes);

        var shared = new BitWriter(SharedHeaderLength);
        var sharedOffset = page.Bytes.Count;
        List<int> ends = [sharedOffset + SharedHeaderLength];
        shared.Append(GroupDeltas, GroupLengthBits);
        ends.Add(sharedOffset + shared.Bytes.Count);
        shared.Append([.. Signed.Select(static signed => signed ? 1U : 0)], 1);
        ends.Add(sharedOffset + shared.Bytes.Count);
        shared.AppendBytes(Signed.Count(static signed => signed) * SignatureBytes);
        ends.Add(sharedOffset + shared.Bytes.Count);
        shared.Append(GroupCounts, GroupCountBits);
        ends.Add(sharedOffset + shared.Bytes.Count);
        WriteSharedHeader(shared.Bytes);

        List<byte> data = [.. page.Bytes, .. shared.Bytes];
        var outlineOffset = data.Count;
        if (Outline is not null)
        {
            var table = new byte[Outline.Length * sizeof(uint)];
            for (var i = 0; i < Outline.Length; i++)
            {
                BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(i * sizeof(uint)), Outline[i]);
            }

            data.AddRange(table);
        }

        return new([.. data], sharedOffset, outlineOffset, [.. ends]);
    }

    /// <summary>Writes a big-endian 16-bit field.</summary>
    /// <param name="bytes">The table.</param>
    /// <param name="at">The offset.</param>
    /// <param name="value">The value.</param>
    private static void Short(List<byte> bytes, int at, int value)
    {
        Span<byte> field = stackalloc byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16BigEndian(field, (ushort)value);
        bytes[at] = field[0];
        bytes[at + 1] = field[1];
    }

    /// <summary>Writes a big-endian 32-bit field.</summary>
    /// <param name="bytes">The table.</param>
    /// <param name="at">The offset.</param>
    /// <param name="value">The value.</param>
    private static void Word(List<byte> bytes, int at, uint value)
    {
        Short(bytes, at, (int)(value >> (ByteBits * sizeof(ushort))));
        Short(bytes, at + sizeof(ushort), (int)(value & ushort.MaxValue));
    }

    /// <summary>Fills the page offset header.</summary>
    /// <param name="bytes">The page section.</param>
    private void WritePageHeader(List<byte> bytes)
    {
        Word(bytes, 0, LeastObjects);
        Word(bytes, SecondAt, FirstObjectLocation);
        Short(bytes, ObjectBitsAt, DeltaObjectBits);
        Word(bytes, LeastLengthAt, LeastPageLength);
        Short(bytes, LengthBitsAt, DeltaPageLengthBits);
        Short(bytes, ContentOffsetBitsAt, ContentOffsetBits);
        Short(bytes, ContentLengthBitsAt, ContentLengthBits);
        Short(bytes, SharedCountBitsAt, SharedCountBits);
        Short(bytes, SharedIdBitsAt, SharedIdBits);
        Short(bytes, NumeratorBitsAt, NumeratorBits);
    }

    /// <summary>Fills the shared object header.</summary>
    /// <param name="bytes">The shared section.</param>
    private void WriteSharedHeader(List<byte> bytes)
    {
        Word(bytes, 0, FirstObjectNumber);
        Word(bytes, SecondAt, FirstObjectOffset);
        Word(bytes, ThirdAt, FirstPageObjects);
        Word(bytes, FourthAt, TotalObjects);
        Short(bytes, GroupCountBitsAt, GroupCountBits);
        Word(bytes, LeastGroupAt, LeastGroupLength);
        Short(bytes, GroupLengthBitsAt, GroupLengthBits);
    }

    /// <summary>Appends big-endian packed values after a header, one byte-aligned run at a time.</summary>
    /// <param name="header">The zeroed header bytes.</param>
    private sealed class BitWriter(int header)
    {
        /// <summary>Gets the bytes so far.</summary>
        internal List<byte> Bytes { get; } = [.. new byte[header]];

        /// <summary>Appends a run of values and pads to a byte.</summary>
        /// <param name="values">The values.</param>
        /// <param name="width">The bits in each; values wider than 32 bits are written as 32.</param>
        internal void Append(uint[] values, int width)
        {
            var used = 0;
            var bits = Math.Min(width, ByteBits * sizeof(uint));
            foreach (var value in values)
            {
                for (var i = bits - 1; i >= 0; i--)
                {
                    if (used % ByteBits == 0)
                    {
                        Bytes.Add(0);
                    }

                    Bytes[^1] |= (byte)(((value >> i) & 1) << (ByteBits - 1 - (used % ByteBits)));
                    used++;
                }
            }
        }

        /// <summary>Appends zero bytes.</summary>
        /// <param name="count">The number of bytes.</param>
        internal void AppendBytes(int count) => Bytes.AddRange(new byte[count]);
    }

    /// <summary>A written hint stream.</summary>
    /// <param name="Data">The decoded bytes.</param>
    /// <param name="SharedOffset">The offset of the shared table.</param>
    /// <param name="OutlineOffset">The offset of the outline table, or the end of the data.</param>
    /// <param name="SectionEnds">Where the shared header, group lengths, signature flags, signatures and group counts end.</param>
    internal sealed record Written(byte[] Data, int SharedOffset, int OutlineOffset, int[] SectionEnds);
}
