// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Barcodes;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks QR code version selection, framing and penalty calculation across packing boundaries.</summary>
public sealed class QrEncoderFuzzTests
{
    /// <summary>The version with special alignment-pattern spacing.</summary>
    private const int FixedSpacingVersion = 32;

    /// <summary>The numeric capacity of version 40 at correction level L.</summary>
    private const int MaxDigits = 7089;

    /// <summary>The width of a finder square without its separator.</summary>
    private const int Finder = 7;

    /// <summary>The number of expensive encoder samples.</summary>
    private const int Samples = 24;

    /// <summary>The number of modules sampled from one input byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Numeric, alphanumeric and byte-mode inputs keep all three finder patterns at every correction level.</summary>
    [Test]
    public void FinderCornersAtEverySize() =>
        Gen.Select(Gen.Char['A', 'Z'], Gen.Enum<PdfQrErrorCorrection>()).Sample(
            static (letter, level) => HasFinders(PdfBarcode.CreateQr("0123456", level))
                && HasFinders(PdfBarcode.CreateQr($"{letter}{letter}{letter}", level))
                && HasFinders(PdfBarcode.CreateQr($"{letter}é", level)),
            iter: Samples);

    /// <summary>The first byte-mode payload exceeding the previous version's full capacity advances to the next symbol.</summary>
    [Test]
    public void AlignmentAndInterleavingAcrossLargeVersions() =>
        Gen.Enum<PdfQrErrorCorrection>().Sample(
            static level =>
            {
                foreach (var version in new[] { Finder, FixedSpacingVersion, QrTables.MaxVersion })
                {
                    var count = QrTables.GetDataBytes(version - 1, level);
                    var text = new string('x', count);
                    var code = PdfBarcode.CreateQr(text, level);
                    if (code.Rows != QrTables.GetSize(version) || code.Text != text || !HasFinders(code))
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Finder);

    /// <summary>Every correction level rejects more digits than the largest symbol can hold.</summary>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task RejectsExcessDigits() =>
        Gen.Select(Gen.Char['0', '9'], Gen.Enum<PdfQrErrorCorrection>()).SampleAsync(
            static async (digit, level) => await Assert.That(() => PdfBarcode.CreateQr(new(digit, MaxDigits + 1), level)).Throws<ArgumentException>(),
            iter: Samples);

    /// <summary>The scalar and packed scores agree even at the machine-word boundary; a cutoff only discards losing masks.</summary>
    [Test]
    public void PenaltyAgreesAcrossPackingBoundary() =>
        Gen.Select(Gen.OneOf([1, Finder, QrPackedPenalty.MaximumSize, QrPackedPenalty.MaximumSize + 1]), FuzzInputs.Bytes).Sample(
            static (side, bytes) =>
            {
                var modules = new bool[side * side];
                for (var i = 0; i < modules.Length && bytes.Length != 0; i++)
                {
                    modules[i] = ((bytes[(i / BitsPerByte) % bytes.Length] >> (i % BitsPerByte)) & 1) != 0;
                }

                var expected = QrPenalty.ScoreScalar(modules, side, int.MaxValue);
                return QrPenalty.Score(modules, side) == expected && QrPenalty.Score(modules, side, expected) == expected && QrPenalty.Score(modules, side, -1) > -1;
            },
            iter: Samples);

    /// <summary>Checks the outer rows of all three finder squares and their separator.</summary>
    /// <param name="code">The generated symbol.</param>
    /// <returns>Whether the symbol has the fixed QR framing.</returns>
    private static bool HasFinders(PdfBarcode code)
    {
        var last = code.Rows - 1;
        return code.Rows == code.Columns && code.Symbology == PdfBarcodeSymbology.QrCode && !code.IsLinear
            && Enumerable.Range(0, Finder).All(i => code.IsDark(i, 0) && code.IsDark(last - i, 0) && code.IsDark(i, last)) && !code.IsDark(Finder, 0);
    }
}
