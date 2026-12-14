// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Generation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks complete binary mapping blocks and their variable-width destinations.</summary>
public sealed class BinaryCMapReaderFuzzTests
{
    /// <summary>How far either side of the signed limit a range starts.</summary>
    private const int Near = 16;

    /// <summary>One valid block of each kind shares metadata but does not overwrite unrelated mapping families.</summary>
    [Test]
    public void MappingFamiliesKeepTheirValues() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (value, vertical) =>
    {
        const byte LowBits = 0x7F;
        var code = (byte)(value & LowBits);
        byte[] bytes =
        [
            vertical ? (byte)1 : (byte)0,
            0xE0, 1, (byte)'x', 0xE1, 1, (byte)'P',
            0, 1, 0, 0x81, 0x7F,
            0x20, 1, 0, 1, code,
            0x50, 0x02, 0, code, 0,
            0x60, 1, 0x70, 1, code,
            0x91, 0x02, 0, 1, 0, (byte)'A', 1,
            0xA1, 1, 0x01, 0x00, 1, 1, code,
            0x83, 1, 0, 0, 0xD8, 0x00, 0xDC, code,
        ];
        var map = BinaryCMapReader.Parse(bytes);
        const int SecondCid = 2;
        const int FarCid = 0x100;
        return map.Vertical == vertical && map.Parent == "P" && map.Codespaces.SequenceEqual([new Codespace(1, 0, byte.MaxValue)])
            && map.Ranges.SequenceEqual([new CidRange(0, 0, code), new(1, 1, code + 1), new(0x70, 0x71, code)])
            && map.Unicode[0] == char.MaxValue + 1 + code && map.Unicode[1] == 'A' && map.Unicode[SecondCid] == 'A'
            && map.Unicode[FarCid] == FarCid + code && map.Unicode[FarCid + 1] == FarCid + code + 1;
    });

    /// <summary>A CID range is kept when its last CID fits a signed number, and refused when it does not.</summary>
    [Test]
    public void CidRangesStayWithinTheSignedWidth() =>
        Gen.Select(Gen.Int[-Near, Near], Gen.Byte[0, Near + Near]).Sample(static (offset, length) =>
        {
            var destination = (long)int.MaxValue + offset;
            byte[] bytes = [0, 0x60, 1, 0, .. Number(length), .. Number(destination)];
            try
            {
                var map = BinaryCMapReader.Parse(bytes);
                return destination + length <= int.MaxValue && map.Ranges.SequenceEqual([new CidRange(0, length, (int)destination)]);
            }
            catch (PdfException exception) when (exception.Error == PdfError.Format)
            {
                return destination + length > int.MaxValue;
            }
        });

    /// <summary>Unicode ranges past the end of a scalar's encoded width do not wrap back into valid characters.</summary>
    [Test]
    public void InvalidUnicodeTailsStayUnmapped() => Gen.Byte.Sample(static value =>
    {
        byte[] bytes =
        [
            0, 0xA1, 1, 0, 0, 1, 0xFF, 0xFF,
            0xA3, 1, 0, value, 1, 0xFF, 0xFF, 0xFF, 0xFF,
            0x81, 1, 0, 0xFF, 0xD8, 0x00,
        ];
        var map = BinaryCMapReader.Parse(bytes);
        return map.Unicode.Length == 1 && map.Unicode[0] == char.MaxValue;
    });

    /// <summary>Writes a number the way the resource stores it: seven bits a byte, the high bit set on all but the last.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Number(long value)
    {
        const long LowSevenBits = 0x7F;
        const long Continuation = 0x80;
        const int NumberBits = 7;
        List<byte> bytes = [(byte)(value & LowSevenBits)];
        for (var rest = value >> NumberBits; rest != 0; rest >>= NumberBits)
        {
            bytes.Insert(0, (byte)((rest & LowSevenBits) | Continuation));
        }

        return [.. bytes];
    }
}
