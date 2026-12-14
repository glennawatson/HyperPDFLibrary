// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks text-string encoding at the byte boundary, including replacement of existing marked strings.</summary>
public sealed class PdfTextFuzzTests
{
    /// <summary>Editing a marked string keeps its Unicode encoding even when its new value fits PDFDocEncoding.</summary>
    [Test]
    public void ReplacementsPreserveUnicode() =>
        Gen.String.Sample(static text =>
        {
            var big = Encoding.BigEndianUnicode;
            byte[] expected = [.. big.GetPreamble(), .. big.GetBytes(text)];
            byte[] utf8 = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)];
            return PdfText.Encode(text, big.GetPreamble(), "1.7").AsSpan().SequenceEqual(expected)
                && PdfText.Encode(text, Encoding.Unicode.GetPreamble(), "2.0").AsSpan().SequenceEqual(expected)
                && PdfText.Encode(text, Encoding.UTF8.GetPreamble(), "1.7").AsSpan().SequenceEqual(utf8)
                && PdfText.EncodeUtf8(text).AsSpan().SequenceEqual(utf8)
                && PdfText.EncodeUtf8(text.AsSpan()).AsSpan().SequenceEqual(utf8);
        });

    /// <summary>Marked byte streams decode identically through the buffer and string APIs, dropping odd UTF-16 tails.</summary>
    [Test]
    public void MarkedBytesMatchFrameworkDecoder() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            foreach (var encoding in new[] { Encoding.BigEndianUnicode, Encoding.Unicode, Encoding.UTF8 })
            {
                byte[] marked = [.. encoding.GetPreamble(), .. bytes];
                var expected = encoding.GetString(encoding.Equals(Encoding.UTF8) ? bytes : bytes.AsSpan(0, bytes.Length & ~1));
                var chars = new char[PdfText.GetDecodedLength(marked)];
                if (PdfText.Decode(marked) != expected || PdfText.Decode(marked, chars) != expected.Length || !chars.AsSpan().SequenceEqual(expected))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Byte sequences that could look like a Unicode mark never hide initial PDFDocEncoding characters.</summary>
    [Test]
    public void EncodersAgreeAtMarkBoundaries() =>
        Gen.Select(Gen.String, Gen.Bool).Sample(static (suffix, utf8) =>
        {
            foreach (var prefix in new[] { "þÿ", "ÿþ", "ï»¿", "é", "€", "˛", "\t", "\u009F", "\u00AD", "字" })
            {
                var text = prefix + suffix;
                var encoded = PdfText.Encode(text, utf8);
                var buffer = new byte[PdfText.MaxEncodedLength(text.Length)];
                var count = PdfText.Encode(text, utf8, buffer);
                if (!buffer.AsSpan(0, count).SequenceEqual(encoded)
                    || !PdfText.Encode(text, utf8 ? "2.0" : "1.7").AsSpan().SequenceEqual(encoded)
                    || !PdfText.Encode(text, [], utf8 ? "2.0" : "1.7").AsSpan().SequenceEqual(encoded))
                {
                    return false;
                }
            }

            return PdfText.Encode(suffix).AsSpan().SequenceEqual(PdfText.Encode(suffix, false))
                && !PdfText.SupportsUtf8(null) && !PdfText.SupportsUtf8(":") && PdfText.SupportsUtf8("9.0");
        });
}
