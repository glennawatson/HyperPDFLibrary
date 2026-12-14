// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks short and long TrueType glyph offsets against the same glyph table.</summary>
public sealed class TrueTypeLocationsFuzzTests
{
    /// <summary>Both encodings return the same offsets, allow empty glyphs and reject descending or out-of-bounds ranges.</summary>
    [Test]
    public void BothLayoutsRespectGlyphBounds() => Gen.Byte.Sample(static seed =>
    {
        var end = (seed + 1) * sizeof(ushort);
        foreach (var wide in new[] { false, true })
        {
            var stride = wide ? sizeof(uint) : sizeof(ushort);
            var table = new byte[stride * 0x03];
            Encode(table.AsSpan(stride), end, wide);
            Encode(table.AsSpan(stride + stride), end, wide);
            var destination = new int[0x03];
            if (!TrueTypeLocations.TryRead(table, end, sizeof(ushort), wide, out var offsets) || !offsets.SequenceEqual(new[] { 0, end, end })
                || TrueTypeLocations.TryRead(table, end, 0, wide, destination)
                || !FuzzInputs.RejectsFormat(() => TrueTypeLocations.TryRead(table, end, -1, wide, out _))
                || !FuzzInputs.RejectsFormat(() => TrueTypeLocations.TryRead(table.AsSpan(1), end, sizeof(ushort), wide, out _))
                || !FuzzInputs.RejectsFormat(() => TrueTypeLocations.TryRead(table, end, sizeof(ushort), wide, destination.AsSpan(1)))
                || !FuzzInputs.RejectsFormat(() => TrueTypeLocations.TryRead(table, -1, sizeof(ushort), wide, destination))
                || !FuzzInputs.RejectsFormat(() => TrueTypeLocations.TryRead(table, end - 1, sizeof(ushort), wide, destination)))
            {
                return false;
            }

            Encode(table.AsSpan(stride + stride), 0, wide);
            if (TrueTypeLocations.TryRead(table, end, sizeof(ushort), wide, destination))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Encodes one absolute glyph offset in a location table.</summary>
    /// <param name="bytes">The table entry.</param>
    /// <param name="offset">The even byte offset.</param>
    /// <param name="wide">Whether the entry stores a full offset.</param>
    private static void Encode(Span<byte> bytes, int offset, bool wide)
    {
        if (wide)
        {
            BinaryPrimitives.WriteInt32BigEndian(bytes, offset);
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)(offset / sizeof(ushort)));
        }
    }
}
