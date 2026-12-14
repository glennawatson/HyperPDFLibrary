// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks compact TrueType outline flags, implied points and incomplete contours.</summary>
public sealed class GlyfOutlineFuzzTests
{
    /// <summary>The length of a header, an endpoint and an empty instruction list.</summary>
    private const int Flags = GlyfOutline.HeaderSize + sizeof(uint);

    /// <summary>Translated two-point contours choose their start according to the first and last on-curve bits.</summary>
    [Test]
    public void ContoursChooseTheRightStart() => Gen.Select(Gen.Byte, Gen.SByte).Sample(static (width, shift) =>
    {
        foreach (var first in new[] { 0, 1 })
        {
            foreach (var last in new[] { 0, 1 })
            {
                byte[] bytes = [.. new byte[Flags], (byte)(0x30 | first), (byte)(0x32 | last), width];
                bytes[GlyfOutline.HeaderSize + 1] = 1;
                var sink = new OutlineRecorder();
                var matrix = FontMatrix.Identity with { E = shift, F = shift };
                GlyfOutline.DecodeSimple(bytes, 1, matrix, ref sink);
                var start = first != 0 ? 0F : width;
                if ((first | last) == 0)
                {
                    start = width / (float)sizeof(ushort);
                }

                var expected = new OutlineRecorder();
                expected.MoveTo(start + shift, shift);
                if (sink.Contours != 1 || sink.Commands[0] != expected.Commands[0] || !FuzzInputs.Near(sink.MinX, shift) || !FuzzInputs.Near(sink.MaxX, width + shift))
                {
                    return false;
                }

                var discard = default(NullOutlineSink);
                GlyfOutline.DecodeSimple(bytes, 1, FontMatrix.Identity, ref discard);
                discard.CubicTo(0, 0, width, shift, shift, width);
            }
        }

        return true;
    });

    /// <summary>Repeated flags generate a long contour; truncation never emits a partial coordinate run.</summary>
    [Test]
    public void CompactRunsAndTruncation() => Gen.Byte.Sample(static extra =>
    {
        const int block = byte.MaxValue + 1;
        var count = block + extra + 1;
        byte[] bytes = [.. new byte[Flags], 0x39, byte.MaxValue, 0x39, extra];
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(GlyfOutline.HeaderSize), (ushort)(count - 1));
        var sink = new OutlineRecorder();
        GlyfOutline.DecodeSimple(bytes, 1, FontMatrix.Identity, ref sink);
        if (sink.Contours != 1 || sink.Commands.Count != count + sizeof(ushort))
        {
            return false;
        }

        var rejected = new OutlineRecorder();
        GlyfOutline.DecodeSimple(bytes.AsSpan(0, bytes.Length - 1), 1, FontMatrix.Identity, ref rejected);
        GlyfOutline.DecodeSimple(bytes.AsSpan(0, Flags), 1, FontMatrix.Identity, ref rejected);
        GlyfOutline.DecodeSimple(bytes.AsSpan(0, Flags - 1), 1, FontMatrix.Identity, ref rejected);
        GlyfOutline.DecodeSimple(bytes, 0, FontMatrix.Identity, ref rejected);
        foreach (var flag in new byte[] { 1, 0x03, 0x05, 0x11, 0x13, 0x21, 0x25 })
        {
            byte[] incomplete = [.. new byte[Flags], flag];
            GlyfOutline.DecodeSimple(incomplete, 1, FontMatrix.Identity, ref rejected);
        }

        return rejected.Commands.Count == 0;
    });

    /// <summary>Endpoints that extend past the point array or move backwards cannot start a new contour.</summary>
    [Test]
    public void InvalidContourEndpointsStopEmission() => Gen.Byte.Sample(static seed =>
    {
        const int contours = 3;
        byte[] record = [.. new byte[GlyfOutline.HeaderSize], 0, 0x02, 0, 0, 0, 0x03, 0, 0, 0x39, 0x03];
        var partial = new OutlineRecorder();
        GlyfOutline.DecodeSimple(record, contours, FontMatrix.Identity, ref partial);
        record[GlyfOutline.HeaderSize + 1] = (byte)Math.Max((int)seed, 0x04);
        var empty = new OutlineRecorder();
        GlyfOutline.DecodeSimple(record, contours, FontMatrix.Identity, ref empty);
        return partial.Contours == 1 && empty.Contours == 0;
    });
}
