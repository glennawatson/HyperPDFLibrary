// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Fonts.Generation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks unsigned, signed and fixed-width CMap numbers and metadata boundaries.</summary>
public sealed class BinaryCMapStreamFuzzTests
{
    /// <summary>Bytes in the largest fixed-width number.</summary>
    private const int Width = 16;

    /// <summary>Payload bits in a variable-width byte.</summary>
    private const int GroupBits = 7;

    /// <summary>The continuation bit.</summary>
    private const byte More = 0x80;

    /// <summary>A big-endian fixed-width integer and its base-128 encoding decode to the same value.</summary>
    [Test]
    public void EncodingsPreserveTheNumber() => Gen.Byte.Array[0, Width].Sample(static bytes =>
    {
        var expected = (UInt128)new BigInteger(bytes, true, true);
        var hex = new BinaryCMapStream(bytes);
        var encoded = Encode(expected);
        var number = new BinaryCMapStream(encoded);
        var signed = new BinaryCMapStream(encoded);
        var magnitude = (Int128)(expected >> 1);
        return hex.ReadHex(bytes.Length) == expected && hex.AtEnd && number.ReadNumber() == expected && number.AtEnd
            && signed.ReadSigned() == ((expected & 1) == 0 ? magnitude : -1 - magnitude) && signed.AtEnd;
    });

    /// <summary>Reading and skipping a generated UTF-16 metadata field stop on the same following byte.</summary>
    [Test]
    public void MetadataStopsAtTheNextField() => FuzzShapes.Cycle(static shape => Gen.Char.Array[shape.Range(0, Width)]).Sample(static chars =>
    {
        var encoded = new List<byte> { (byte)chars.Length };
        foreach (var value in chars)
        {
            encoded.AddRange(Encode(value));
        }

        encoded.Add(byte.MaxValue);
        var bytes = encoded.ToArray();
        var reader = new BinaryCMapStream(bytes);
        var skipping = new BinaryCMapStream(bytes);
        skipping.SkipString();
        return reader.ReadString().AsSpan().SequenceEqual(chars) && reader.ReadByte() == byte.MaxValue && skipping.ReadByte() == byte.MaxValue && reader.AtEnd && skipping.AtEnd;
    });

    /// <summary>Truncated, overflowing and overlong representations are refused before they can consume a following field.</summary>
    [Test]
    public void BoundsAreEnforced() => Gen.Byte.Sample(static extra =>
    {
        const int Overlong = 20;
        foreach (var fill in new[] { More, byte.MaxValue })
        {
            var bytes = Enumerable.Repeat(fill, Overlong).Append(extra).ToArray();
            if (!InvalidNumber(bytes))
            {
                return false;
            }
        }

        foreach (var size in new[] { -1, 1, Width + 1 })
        {
            try
            {
                var reader = new BinaryCMapStream([]);
                _ = reader.ReadHex(size);
                return false;
            }
            catch (PdfException)
            {
                // No bytes are available at any of the requested widths.
            }
        }

        return InvalidNumber([]) && InvalidMetadata([1]) && InvalidMetadata([0xA0, 1]) && InvalidMetadata([1, 0x84, 0x80, 0]);
    });

    /// <summary>Encodes a number in most-significant-group-first order.</summary>
    /// <param name="value">The unsigned integer.</param>
    /// <returns>The encoded bytes.</returns>
    private static byte[] Encode(UInt128 value)
    {
        var groups = new List<byte> { (byte)(value & (More - 1)) };
        for (value >>= GroupBits; value != 0; value >>= GroupBits)
        {
            groups.Add((byte)(More | (byte)(value & (More - 1))));
        }

        groups.Reverse();
        return groups.ToArray();
    }

    /// <summary>Checks rejection of a variable-width number.</summary>
    /// <param name="bytes">The representation.</param>
    /// <returns>Whether the reader rejected it.</returns>
    private static bool InvalidNumber(byte[] bytes)
    {
        try
        {
            var reader = new BinaryCMapStream(bytes);
            _ = reader.ReadNumber();
            return false;
        }
        catch (PdfException)
        {
            return true;
        }
    }

    /// <summary>Checks rejection of an invalid metadata field.</summary>
    /// <param name="bytes">The representation.</param>
    /// <returns>Whether the reader rejected it.</returns>
    private static bool InvalidMetadata(byte[] bytes)
    {
        try
        {
            var reader = new BinaryCMapStream(bytes);
            _ = reader.ReadString();
            return false;
        }
        catch (PdfException)
        {
            return true;
        }
    }
}
