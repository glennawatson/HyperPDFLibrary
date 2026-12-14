// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Content;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how the reader separates binary inline image bytes from subsequent operators.</summary>
public sealed class ContentReaderFuzzTests
{
    /// <summary>A known unfiltered row may contain any binary bytes, including a convincing end marker.</summary>
    [Test]
    public void KnownSizePrecedesEndMarkerSearch() =>
        Gen.Select(FuzzInputs.Bytes, Gen.OneOf(string.Empty, " ", "\r\n", "\t ")).Sample(static (data, separator) =>
        {
            byte[] pixels = [.. "a EI q Q "u8, .. data];
            var dictionary = $" /W {pixels.Length} /H 1 /CS /G /BPC 8";
            byte[] page = [.. Encoding.ASCII.GetBytes($"BI{dictionary} ID "), .. pixels, .. Encoding.ASCII.GetBytes(separator), .. "EI Q"u8];
            var reader = new ContentReader(page, new(), new ContentOperand[ContentReader.OperandSlots]);
            return reader.Next(out var image) && image == ContentOperator.BeginInlineImage && reader.Content[reader.InlineImageData].SequenceEqual(pixels)
                && Encoding.ASCII.GetString(reader.Content[reader.InlineImageDictionary]) == dictionary && reader.Next(out var restore) && restore == ContentOperator.Restore
                && !reader.Next(out _);
        });

    /// <summary>Binary bytes and embedded letters do not complete an unknown-size image; the real delimiter does.</summary>
    [Test]
    public void ScanningChecksBothTokenBoundariesAndFollowingContent() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (value, endAtEof) =>
        {
            byte[] pixels = [.. "EI FEI EIxyz EI "u8, byte.MaxValue, value];
            byte[] page = [.. "BI /F /Fl ID "u8, .. pixels, .. " EI"u8, .. endAtEof ? ReadOnlySpan<byte>.Empty : " q"u8];
            var reader = new ContentReader(page, new(), new ContentOperand[ContentReader.OperandSlots]);
            return reader.Next(out var image) && image == ContentOperator.BeginInlineImage && reader.Content[reader.InlineImageData].SequenceEqual(pixels)
                && (endAtEof ? !reader.Next(out _) : reader.Next(out var op) && op == ContentOperator.Save);
        });

    /// <summary>When operands exceed the supplied slots, the reader keeps the last numbers in their original order.</summary>
    [Test]
    public void ExtraOperandsDropTheOldest() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (count, prefix) =>
        {
            var numbers = Enumerable.Range(prefix, count + 1).ToArray();
            var bytes = Encoding.ASCII.GetBytes($"{string.Join(' ', numbers)} m");
            var reader = new ContentReader(bytes, new(), new ContentOperand[ContentReader.OperandSlots]);
            if (!reader.Next(out var op) || op != ContentOperator.MoveTo || reader.OperandCount != Math.Min(numbers.Length, ContentReader.OperandSlots))
            {
                return false;
            }

            var skipped = numbers.Length - reader.OperandCount;
            for (var i = 0; i < reader.OperandCount; i++)
            {
                if (reader.Operand(i).Kind != ContentOperandKind.Number || (int)reader.Number(i) != numbers[skipped + i])
                {
                    return false;
                }
            }

            return reader.Operand(-1) == default && reader.Operand(reader.OperandCount) == default;
        });
}
