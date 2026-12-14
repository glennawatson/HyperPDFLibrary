// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Barcodes;
using HyperPdfLibrary.Tests.Barcodes;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks data region placement and the finder edges across the whole square ECC 200 size table.</summary>
public sealed class DataMatrixPlacementFuzzTests
{
    /// <summary>The data capacity of the largest square symbol.</summary>
    private const int Maximum = 1558;

    /// <summary>The number of generated patterns for the complete size table.</summary>
    private const int Samples = 8;

    /// <summary>The number of bits in one data or correction word.</summary>
    private const int WordBits = 8;

    /// <summary>The ASCII-mode codewords for an exclamation point, two upper-shifted UTF-8 bytes, a digit and a letter.</summary>
    private const int ExtendedBytes = 7;

    /// <summary>The samples used for the public encoder.</summary>
    private const int MatrixSamples = 120;

    /// <summary>Every module of every supported square identifies the same message bit as the full Annex F placement.</summary>
    [Test]
    public void EverySquareMatchesAnnexF() =>
        Gen.Bool.Sample(
            static invert =>
            {
                for (var next = 1; next <= Maximum;)
                {
                    var size = DataMatrixSizes.Find(next);
                    var map = DataMatrixAnnexF.Map(size.MappingSide, size.MappingSide);
                    var words = new byte[size.DataBytes + size.EccBytes];
                    var bits = words.Length * WordBits;

                    // Distinct binary labels distinguish every source bit. Complementary patterns distinguish fixed modules.
                    for (var plane = 1; plane <= bits; plane <<= 1)
                    {
                        Array.Clear(words);
                        for (var bit = 0; bit < bits; bit++)
                        {
                            if ((((bit + 1) & plane) != 0) != invert)
                            {
                                words[bit / WordBits] |= (byte)(0x80 >> (bit % WordBits));
                            }
                        }

                        var actual = DataMatrixPlacement.Place(size.MappingSide, words);
                        for (var cell = 0; cell < map.Length; cell++)
                        {
                            var label = map[cell];
                            var expected = label < 0 || (label > 0 && (((label & plane) != 0) != invert));
                            if (actual[cell] != expected)
                            {
                                return false;
                            }
                        }
                    }

                    next = size.DataBytes + 1;
                }

                return true;
            },
            iter: Samples);

    /// <summary>Placing codewords preserves all their set bits, and unused bits remain fixed for every input.</summary>
    [Test]
    public void EverySquarePreservesCodewordBits() =>
        Gen.Byte.Sample(
            static mask =>
            {
                var next = 1;
                while (next <= Maximum)
                {
                    var size = DataMatrixSizes.Find(next);
                    var length = size.DataBytes + size.EccBytes;
                    var words = new byte[length];
                    for (var i = 0; i < length; i++)
                    {
                        words[i] = (byte)(i ^ mask);
                    }

                    var fixedDark = DataMatrixPlacement.Place(size.MappingSide, []).Count(static b => b);
                    var placed = DataMatrixPlacement.Place(size.MappingSide, words);
                    if (placed.Count(static b => b) != fixedDark + words.Sum(static b => BitOperations.PopCount(b)))
                    {
                        return false;
                    }

                    next = size.DataBytes + 1;
                }

                return true;
            },
            iter: Samples);

    /// <summary>Digit pairs compress, extended UTF-8 bytes expand and every output has solid left and bottom finder edges.</summary>
    [Test]
    public void SquareFinderMatchesCapacity() =>
        Gen.Select(Gen.Int[1, Maximum], Gen.OneOf(["11", "Z", "!é1A"])).Sample(
            static (count, unit) =>
            {
                var data = string.Concat(Enumerable.Repeat(unit, count));
                PdfBarcode code;
                try
                {
                    code = PdfBarcode.CreateDataMatrix(data);
                }
                catch (ArgumentException)
                {
                    return unit == "!é1A" && count * ExtendedBytes > Maximum;
                }

                var bytes = unit == "!é1A" ? count * ExtendedBytes : count;
                return code.Rows == DataMatrixSizes.Find(bytes).Side && code.Rows == code.Columns && code.Text == data
                    && Enumerable.Range(0, code.Columns).All(i => code.IsDark(0, i) && code.IsDark(i, code.Rows - 1));
            },
            iter: MatrixSamples);
}
