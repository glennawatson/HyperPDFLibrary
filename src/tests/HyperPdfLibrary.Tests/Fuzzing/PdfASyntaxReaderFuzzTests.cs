// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the bytes and positions that the PDF/A lexical rules read.</summary>
public sealed class PdfASyntaxReaderFuzzTests
{
    /// <summary>Every unrecognised escape preserves its byte, including control bytes and escaped delimiters.</summary>
    [Test]
    public void UnknownEscapesPreserveEveryByte() =>
        Gen.Byte.Sample(static start =>
        {
            using var buffer = new PdfASyntaxBuffer();
            for (var offset = 0; offset <= byte.MaxValue; offset++)
            {
                var value = (byte)(start + offset);
                if (value is (byte)'n' or (byte)'r' or (byte)'t' or (byte)'b' or (byte)'f' or (byte)'\n' or (byte)'\r' or (>= (byte)'0' and <= (byte)'7'))
                {
                    continue;
                }

                byte[] literal = [(byte)'(', (byte)'\\', value, (byte)')'];
                var reader = new PdfASyntaxReader(literal, 0, buffer);
                reader.Next();
                if (reader.Value.Length != 1 || reader.Value[0] != value)
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Literal escapes emit their decoded byte. Continuations and a backslash at the end produce no byte.</summary>
    [Test]
    public void LiteralEscapesDecodeWithoutCountingContinuations() =>
        Gen.Select(Gen.Byte, Gen.OneOf(string.Empty, "\r", "\n", "\r\n", "\rX")).Sample(static (value, ending) =>
        {
            const int octalBase = 8;
            const int octalDigits = 3;
            var octal = Convert.ToString(value, octalBase).PadLeft(octalDigits, '0');
            var raw = Encoding.ASCII.GetBytes($"(\\n\\r\\t\\b\\f\\(\\)\\\\\\{octal}\\{ending}");
            using var buffer = new PdfASyntaxBuffer();
            var reader = new PdfASyntaxReader(raw, 0, buffer);
            reader.Next();
            byte[] decoded = [.. "\n\r\t\b\f()\\"u8, value];
            return reader.Kind == PdfASyntaxToken.LiteralString && reader.Position == raw.Length
                && reader.Value.SequenceEqual(ending.EndsWith('X') ? [.. decoded, (byte)'X'] : decoded);
        });

    /// <summary>ASCII85 is counted as a non-hex string. A missing terminator consumes the rest of the input.</summary>
    [Test]
    public void Base85AndTruncatedNameEscapesKeepTokenBoundaries() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (value, closed) =>
        {
            var digits = value.ToString(CultureInfo.InvariantCulture);
            var text = $"<~{digits}{(closed ? "~> /#" : string.Empty)}";
            using var buffer = new PdfASyntaxBuffer();
            var reader = new PdfASyntaxReader(Encoding.ASCII.GetBytes(text), 0, buffer);
            reader.Next();
            if (reader.Kind != PdfASyntaxToken.HexString || reader.OnlyHex || reader.HexCount != 0 || !reader.Value.IsEmpty)
            {
                return false;
            }

            reader.Next();
            return reader.Position == text.Length && (closed ? reader.Kind == PdfASyntaxToken.Name && reader.Value.SequenceEqual("#"u8) : reader.Kind == PdfASyntaxToken.End);
        });

    /// <summary>A real with too many integral digits for a long rounds to a saturated magnitude.</summary>
    [Test]
    public void LargeRealsSaturateBeforeApplyingTheSign() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (fraction, negative) =>
        {
            var text = string.Create(CultureInfo.InvariantCulture, $"{(negative ? "-" : "+")}{ulong.MaxValue}.{fraction}");
            using var buffer = new PdfASyntaxBuffer();
            var reader = new PdfASyntaxReader(Encoding.ASCII.GetBytes(text), 0, buffer);
            reader.Next();
            return reader.Kind == PdfASyntaxToken.Real && reader.Integer == (negative ? -long.MaxValue : long.MaxValue);
        });
}
