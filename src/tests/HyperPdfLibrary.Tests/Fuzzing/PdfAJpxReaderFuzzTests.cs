// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the JPEG 2000 boxes from which PDF/A validation reads channel counts, precision and colour information.</summary>
public sealed class PdfAJpxReaderFuzzTests
{
    /// <summary>An extended box length.</summary>
    private const string Extended = "extended";

    /// <summary>A box's length and type together take eight bytes.</summary>
    private const int HeaderSize = 8;

    /// <summary>The image header has fixed dimensions, channel count, bit depth and flags.</summary>
    private const int ImageHeaderSize = 14;

    /// <summary>The component count follows the height and width.</summary>
    private const int ChannelsOffset = 8;

    /// <summary>The depth follows the component count.</summary>
    private const int DepthOffset = 10;

    /// <summary>The offset of the four-character box type.</summary>
    private const int TypeOffset = 4;

    /// <summary>The enumerated RGB colour space.</summary>
    private const byte Rgb = 16;

    /// <summary>Gets the twelve signature bytes that identify JP2.</summary>
    private static ReadOnlySpan<byte> Signature => [0, 0, 0, 0x0C, 0x6A, 0x50, 0x20, 0x20, 0x0D, 0x0A, 0x87, 0x0A];

    /// <summary>ICC profiles keep their raw bytes. A second approximate specification cannot replace an already selected profile.</summary>
    [Test]
    public void EmbeddedProfilesRetainTheFirstSelectedBytes() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (stamp, approximate, again) =>
        {
            const byte icc = 2;
            const int spaceOffset = 16;
            byte[] profile = [.. new byte[spaceOffset], .. "RGB "u8, stamp];
            byte[] contents = [icc, 0, approximate ? (byte)1 : (byte)0, .. profile];
            var first = Box("colr"u8, contents);
            contents[^1] ^= byte.MaxValue;
            var children = again ? (byte[])[.. first, .. Box("colr"u8, contents)] : first;
            var result = PdfAJpxReader.Parse([.. Signature, .. Box("jp2h"u8, children)]);
            return result.Space?.Profile is { } selected ? (!again || approximate) && selected.AsSpan().SequenceEqual(profile) : again && !approximate;
        });

    /// <summary>A partially available colour box counts once its declared payload can hold the fixed fields, even if the actual bytes end earlier.</summary>
    [Test]
    public void ColourPayloadsHaveIndependentDeclaredAndActualLengths() =>
        Gen.Select(Gen.Byte[1, TypeOffset], Gen.Byte[0, HeaderSize], Gen.Byte[0, HeaderSize]).Sample(static (method, claimed, present) =>
        {
            const int colourFields = 3;
            var payload = new byte[HeaderSize];
            payload[0] = method;
            var box = Box("colr"u8, payload.AsSpan(0, present));
            BinaryPrimitives.WriteInt32BigEndian(box, HeaderSize + claimed);
            var header = Box("jp2h"u8, box);
            BinaryPrimitives.WriteInt32BigEndian(header, 0);
            var result = PdfAJpxReader.Parse([.. Signature, .. header]);
            return result.ColourSpecifications == (claimed >= colourFields ? 1 : 0) && result.Channels == 0;
        });

    /// <summary>A zero-length top-level box swallows later siblings. Short and negative lengths cannot create a valid nested image header.</summary>
    [Test]
    public void InvalidBoxLengthsCannotReachTheNextImage() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("free", "jp2h", "ihdr", Extended)),
            Gen.Const(shape.Pick(0, 1, HeaderSize - 1, HeaderSize, HeaderSize + 1)))).Sample(static (kind, length) =>
        {
            var child = Box("ihdr"u8, [1]);
            var box = kind switch { "free" => Box("free"u8, []), "jp2h" => Box("jp2h"u8, []), _ => child };
            BinaryPrimitives.WriteInt32BigEndian(box, length);
            if (kind == Extended)
            {
                box = [.. Box("free"u8, []), .. new byte[HeaderSize]];
                BinaryPrimitives.WriteInt32BigEndian(box, 1);
                BinaryPrimitives.WriteInt64BigEndian(box.AsSpan(HeaderSize), -1);
            }

            byte[] bytes = kind is "ihdr" or Extended ? [.. Signature, .. Box("jp2h"u8, box)] : [.. Signature, .. box];
            return PdfAJpxReader.Parse(bytes) == PdfAJpxHeader.Empty;
        });

    /// <summary>An extended length cannot move the cursor backward. Incomplete fields give no value and consume the remaining data.</summary>
    [Test]
    public void SkipIsBoundedByRemainingBytes() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Byte, Gen.Const(shape.Pick(-1L, 0L, 1L, long.MaxValue)), Gen.Const(shape.Flag()))).Sample(static (count, skip, negative) =>
        {
            var bytes = new byte[count + 1];
            var reader = new PdfAJpxCursor(bytes, 1);
            reader.Skip(skip);
            var position = 1 + Math.Clamp(skip, 0, count);
            var length = negative ? -1 : count;
            var expected = length >= 0 && bytes.Length - position >= length;
            return reader.Position == position && reader.TryRead(length, out var slice) == expected && slice.Length == (expected ? length : 0);
        });

    /// <summary>Each complete component field survives a later truncated field. Extended and run-to-end header boxes preserve the same result.</summary>
    [Test]
    public void HeaderFieldsSurviveIndependentTruncation() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.UShort,
            Gen.Byte,
            Gen.Const(shape.Pick("ordinary", Extended, "open")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (channels, precision, encoding, zeroImage, damaged) =>
        {
            var image = new byte[ImageHeaderSize];
            BinaryPrimitives.WriteUInt16BigEndian(image.AsSpan(ChannelsOffset), channels);
            image[DepthOffset] = precision;
            var entry = Box("ihdr"u8, image);
            if (zeroImage)
            {
                BinaryPrimitives.WriteInt32BigEndian(entry, 0);
            }

            var box = Box("jp2h"u8, entry);
            if (encoding == Extended)
            {
                box = [.. box.AsSpan(0, HeaderSize), .. new byte[HeaderSize], .. entry];
                BinaryPrimitives.WriteInt32BigEndian(box, 1);
                BinaryPrimitives.WriteInt64BigEndian(box.AsSpan(HeaderSize), box.Length);
            }
            else if (encoding == "open")
            {
                BinaryPrimitives.WriteInt32BigEndian(box, 0);
            }

            byte[] bytes = [.. Signature, .. box];
            if (damaged)
            {
                bytes[HeaderSize] ^= byte.MaxValue;
            }

            var canRead = !damaged && (!zeroImage || encoding == "open");
            var start = bytes.Length - image.Length;
            for (var length = 0; length <= bytes.Length; length++)
            {
                var result = PdfAJpxReader.Parse(bytes.AsSpan(0, length));
                if (result.Channels != (canRead && length >= start + DepthOffset ? channels : 0) || result.BitDepth != (canRead && length > start + DepthOffset ? (sbyte)precision + 1 : 0))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Unknown boxes do not change the declared channel count or bit depth.</summary>
    [Test]
    public void ReadsImageAndColourBoxesIndependently() =>
        Gen.Select(Gen.UShort, Gen.Byte[0, (byte)sbyte.MaxValue], Gen.Bool, FuzzInputs.Bytes).Sample(static (channels, depth, perChannel, extra) =>
        {
            var image = new byte[ImageHeaderSize];
            BinaryPrimitives.WriteUInt16BigEndian(image.AsSpan(ChannelsOffset), channels);
            image[DepthOffset] = depth;
            byte[] children =
            [
                .. Box("ihdr"u8, image),
                .. Box("free"u8, extra),
                .. perChannel ? Box("bpcc"u8, [depth]) : [],
                .. Box("colr"u8, [1, 0, 0, 0, 0, 0, Rgb]),
            ];
            var read = PdfAJpxReader.Parse([.. Signature, .. Box("free"u8, extra), .. Box("jp2h"u8, children)]);
            return read.Channels == channels && read.BitDepth == depth + 1 && read.HasBitsPerComponentBox == perChannel
                && read.ColourSpecifications == 1 && read.Method == 1 && read.EnumeratedSpace == Rgb;
        });

    /// <summary>An approximate colour specification wins over a non-approximate one, independently of their order.</summary>
    [Test]
    public void ApproximateColourSelectionDoesNotDependOnPosition() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (enumerated, first) =>
        {
            var exact = Box("colr"u8, [1, 0, 0, 0, 0, 0, Rgb]);
            var approximate = Box("colr"u8, [1, 0, 1, 0, 0, 0, enumerated]);
            var header = Box("jp2h"u8, first ? [.. approximate, .. exact] : [.. exact, .. approximate]);
            var read = PdfAJpxReader.Parse([.. Signature, .. header]);
            const int count = 2;
            return read.ColourSpecifications == count && read.ApproximateSpecifications == 1
                && read.Method == 1 && read.EnumeratedSpace == enumerated;
        });

    /// <summary>Writes one JP2 box with a 32-bit big-endian length.</summary>
    /// <param name="type">The four type bytes.</param>
    /// <param name="payload">The box content.</param>
    /// <returns>The complete box.</returns>
    private static byte[] Box(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        var box = new byte[HeaderSize + payload.Length];
        BinaryPrimitives.WriteInt32BigEndian(box, box.Length);
        type.CopyTo(box.AsSpan(TypeOffset));
        payload.CopyTo(box.AsSpan(HeaderSize));
        return box;
    }
}
