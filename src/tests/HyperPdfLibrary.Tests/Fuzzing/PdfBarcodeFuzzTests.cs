// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Barcodes;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks linear barcode framing, checksums, square finder patterns and drawing.</summary>
public sealed class PdfBarcodeFuzzTests
{
    /// <summary>The width of an EAN-13 symbol without its quiet zone.</summary>
    private const int EanWidth = 95;

    /// <summary>The number of data digits in an EAN-13 symbol.</summary>
    private const int EanData = 12;

    /// <summary>The digit radix.</summary>
    private const int Radix = 10;

    /// <summary>The weight of alternating EAN digits.</summary>
    private const int Weight = 3;

    /// <summary>The width of a non-stop Code 128 character.</summary>
    private const int SymbolWidth = 11;

    /// <summary>The width of the Code 128 stop character.</summary>
    private const int StopWidth = 13;

    /// <summary>Twice the checksum modulus, a period of the sum of consecutive weights modulo 103.</summary>
    private const int CheckPeriod = 206;

    /// <summary>The repetitions needed to cross a signed 32-bit sum of weighted symbol values.</summary>
    private const int Periods = 40;

    /// <summary>The side of the page in points.</summary>
    private const int Side = 100;

    /// <summary>The number of documents sampled for drawing and matrix encoding.</summary>
    private const int Samples = 32;

    /// <summary>EAN accepts the independent check digit and interleaved pairs pad just odd digit counts.</summary>
    [Test]
    public void DecimalSymbols() =>
        Gen.Char['0', '9'].Array[EanData].Sample(static chars =>
        {
            var digits = new string(chars);
            var sum = chars.Select(static (c, i) => (c - '0') * ((i & 1) == 0 ? 1 : Weight)).Sum();
            var check = (char)('0' + ((Radix - (sum % Radix)) % Radix));
            var longer = PdfBarcode.CreateEan13($"{digits}{check}");
            var shorter = PdfBarcode.CreateEan13(digits);
            var odd = PdfBarcode.CreateInterleaved2Of5(digits[1..]);
            var even = PdfBarcode.CreateInterleaved2Of5(digits);
            return shorter.Columns == EanWidth && shorter.Symbology == PdfBarcodeSymbology.Ean13 && shorter.Text == longer.Text
                && Enumerable.Range(0, EanWidth).All(i => shorter.IsDark(i, 0) == longer.IsDark(i, 0)) && odd.Text == $"0{digits[1..]}" && even.Text == digits;
        });

    /// <summary>Control characters, printable characters and digit runs can switch Code 128 sets in either direction.</summary>
    [Test]
    public void MixedCodeSets() =>
        Gen.OneOf(["\0", "\u007f", "Z", "xy", "12", "1234", "12345"]).Array[1, Samples].Sample(static parts =>
        {
            var input = string.Concat(parts);
            var barcode = PdfBarcode.CreateCode128(input);
            return barcode.Text == input && barcode.IsLinear && barcode.IsDark(0, 0) && barcode.IsDark(barcode.Columns - 1, 0)
                && (barcode.Columns - StopWidth) % SymbolWidth == 0;
        });

    /// <summary>Long Code 128 messages keep the modular checksum even when the unreduced sum exceeds an integer.</summary>
    [Test]
    public void LongChecksumsArePeriodic() =>
        Gen.Int[1, Samples].Sample(
            static count =>
            {
                var shortCode = PdfBarcode.CreateCode128(new('~', count));
                var longCode = PdfBarcode.CreateCode128(new('~', count + (Periods * CheckPeriod)));
                return Enumerable.Range(1, SymbolWidth + StopWidth).All(i => shortCode.IsDark(shortCode.Columns - i, 0) == longCode.IsDark(longCode.Columns - i, 0));
            },
            iter: Samples);

    /// <summary>Invalid lengths, alphabets and check digits are rejected before a symbol is emitted.</summary>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task InvalidTextIsRejected() =>
        Gen.Char['0', '9'].Array[EanData].SampleAsync(
            static async chars =>
            {
                var digits = new string(chars);
                var valid = PdfBarcode.CreateEan13(digits).Text;
                var wrong = (char)('0' + ((valid[^1] - '0' + 1) % Radix));
                await Assert.That(() => PdfBarcode.CreateEan13($"{digits}{wrong}")).Throws<ArgumentException>();
                await Assert.That(() => PdfBarcode.CreateEan13(digits[1..])).Throws<ArgumentException>();
                await Assert.That(() => PdfBarcode.CreateEan13($"!{digits[1..]}")).Throws<ArgumentException>();
                await Assert.That(() => PdfBarcode.CreateInterleaved2Of5($"{digits}x")).Throws<ArgumentException>();
                await Assert.That(() => PdfBarcode.CreateCode39($"{digits}*")).Throws<ArgumentException>();
                await Assert.That(() => PdfBarcode.CreateCode39($"{digits}a")).Throws<ArgumentException>();
                await Assert.That(() => PdfBarcode.CreateCode128($"{digits}é")).Throws<ArgumentException>();
            },
            iter: Samples);

    /// <summary>Every kind fits a page box, with or without a painted quiet zone.</summary>
    [Test]
    public void DrawGeneratedSymbols() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Enum<PdfQrErrorCorrection>()).Sample(
            static (id, background, correction) =>
            {
                var text = id.ToString(CultureInfo.InvariantCulture);
                PdfBarcode[] barcodes = [PdfBarcode.CreateCode39(text), PdfBarcode.CreateQr(text, correction), PdfBarcode.CreateDataMatrix($"é{id}1A")];
                var creator = new PdfDocumentCreator(new());
                var style = background ? PdfBarcodeStyle.Default : new(PdfCanvasColor.Black, null);
                var canvas = creator.BeginPage(Side, Side);
                foreach (var barcode in barcodes)
                {
                    canvas.DrawBarcode(barcode, style, new(0, 0, Side, Side));
                }

                _ = canvas.Finish();
                canvas.Dispose();
                using var document = PdfDocumentReader.Open(creator.ToArray(), null);
                return document.PageCount == 1;
            },
            iter: Samples);
}
