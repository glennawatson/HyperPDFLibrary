// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace HyperPdfLibrary.Media.U3d;

/// <summary>Splits a region of a U3D file into blocks (ECMA-363 9.2): a type, two sizes, then the data and meta data sections, each padded to four bytes.</summary>
internal static class U3dFrames
{
    /// <summary>The position of the data size in a block's frame.</summary>
    private const int DataSizeOffset = 4;

    /// <summary>The position of the meta data size in a block's frame.</summary>
    private const int MetaSizeOffset = 8;

    /// <summary>The bytes of a block's type, data size and meta data size.</summary>
    private const int FrameLength = 12;

    /// <summary>The alignment of blocks and their sections.</summary>
    private const int Alignment = 4;

    /// <summary>Finds the next block in a region.</summary>
    /// <param name="region">The bytes from the start of the first block to the end of the region.</param>
    /// <param name="at">The position of the block, moved past it.</param>
    /// <returns>The block, or <see langword="null"/> when the region ends or the block is cut short.</returns>
    internal static U3dBlock? Next(ReadOnlyMemory<byte> region, ref int at)
    {
        var rest = region[at..];
        if (ReadLayout(rest.Span) is not { } layout)
        {
            return null;
        }

        at += layout.Length;
        return new(layout.Type, rest[layout.Data], rest[layout.Meta]);
    }

    /// <summary>Finds both sections of a block. Only padding after the final section may be absent.</summary>
    /// <param name="frame">The bytes starting at the block header.</param>
    /// <returns>The layout, or null when a header field or section is incomplete.</returns>
    internal static Layout? ReadLayout(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < FrameLength)
        {
            return null;
        }

        var type = BinaryPrimitives.ReadUInt32LittleEndian(frame);
        var dataSize = BinaryPrimitives.ReadUInt32LittleEndian(frame[DataSizeOffset..]);
        var metaSize = BinaryPrimitives.ReadUInt32LittleEndian(frame[MetaSizeOffset..]);
        var padded = Padded(dataSize);
        var end = FrameLength + (metaSize == 0 ? dataSize : padded + metaSize);
        if (end > frame.Length)
        {
            return null;
        }

        var length = (int)Math.Min(FrameLength + padded + Padded(metaSize), frame.Length);
        return new(type, FrameLength..(FrameLength + (int)dataSize), (int)(end - metaSize)..(int)end, length);
    }

    /// <summary>Gets the length of a section after padding it to the alignment.</summary>
    /// <param name="length">The section's length.</param>
    /// <returns>The padded length.</returns>
    private static long Padded(uint length) => (((long)length + Alignment) - 1) / Alignment * Alignment;

    /// <summary>The sections of one validated block.</summary>
    /// <param name="Type">The block type.</param>
    /// <param name="Data">The data section, relative to the start of the header.</param>
    /// <param name="Meta">The metadata section, relative to the start of the header.</param>
    /// <param name="Length">The bytes occupied by the block, including available trailing padding.</param>
    internal readonly record struct Layout(uint Type, Range Data, Range Meta, int Length);
}
