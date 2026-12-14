// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Graphics.Colors;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks vector lane selection and scalar tails against single-pixel CMYK conversion.</summary>
public sealed class CmykConverterFuzzTests
{
    /// <summary>The number of output channels in RGB order.</summary>
    private const int RgbBytes = 3;

    /// <summary>Each supported lane width returns exactly the same bytes as the per-pixel conversion.</summary>
    [Test]
    public void LaneWidthsAndScalarTailsAgree() => FuzzInputs.Bytes.Sample(static pixels =>
    {
        var count = pixels.Length / CmykKernel.BytesPerPixel;
        var output = new byte[count * CmykKernel.BytesPerPixel];
        var expected = new byte[output.Length];
        for (var i = 0; i < count; i++)
        {
            var offset = i * CmykKernel.BytesPerPixel;
            var pixel = pixels.AsSpan(offset, CmykKernel.BytesPerPixel);
            BinaryPrimitives.WriteUInt32LittleEndian(expected.AsSpan(offset), CmykConverter.ToBgra(pixel[0], pixel[1], pixel[RgbBytes - 1], pixel[^1]));
        }

        foreach (var width in Enum.GetValues<CmykLaneWidth>())
        {
            output.AsSpan().Clear();
            CmykConverter.ToBgraRow(pixels, output, count, width, new(BitConverter.IsLittleEndian, true, true, true));
            if (!expected.AsSpan().SequenceEqual(output))
            {
                return false;
            }

            CmykConverter.ToBgraRow(pixels, output, count, width, new(true, false, false, false));
            if (!expected.AsSpan().SequenceEqual(output))
            {
                return false;
            }
        }

        CmykConverter.ToBgraRow(pixels, output, count, CmykLaneWidth.Widest, new(false, true, true, true));
        return expected.AsSpan().SequenceEqual(output);
    });

    /// <summary>Dropping alpha produces RGB triples in red-first order with the same colours as BGRA conversion.</summary>
    [Test]
    public void RgbPackingPreservesColor() => FuzzInputs.Bytes.Sample(static pixels =>
    {
        var count = pixels.Length / CmykKernel.BytesPerPixel;
        var bgra = new byte[count * CmykKernel.BytesPerPixel];
        var rgb = new byte[count * RgbBytes];
        var scalar = new byte[rgb.Length];
        CmykConverter.ToBgraRow(pixels, bgra, count);
        CmykConverter.ToRgbRow(pixels, rgb, count);
        CmykConverter.ToRgbRow(pixels, scalar, count, false);
        for (var i = 0; i < count; i++)
        {
            var offset = i * CmykKernel.BytesPerPixel;
            var triple = rgb.AsSpan(i * RgbBytes, RgbBytes);
            if (triple[0] != bgra[offset + RgbBytes - 1] || triple[1] != bgra[offset + 1] || triple[^1] != bgra[offset])
            {
                return false;
            }
        }

        return rgb.AsSpan().SequenceEqual(scalar);
    });
}
