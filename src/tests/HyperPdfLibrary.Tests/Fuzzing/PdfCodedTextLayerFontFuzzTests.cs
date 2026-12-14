// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TextLayer;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks two-byte OCR codes, missing widths and short destinations.</summary>
public sealed class PdfCodedTextLayerFontFuzzTests
{
    /// <summary>Text containing two mapped scalars and one unmapped character.</summary>
    private const string Word = "😀?A";

    /// <summary>The two mapped characters in the word.</summary>
    private const int MappedCharacters = 2;

    /// <summary>Checks encoded bytes and advances for every destination size around a word.</summary>
    [Test]
    public void OnlyCompleteMappedCodesContributeToTheExtent() =>
        Gen.Select(Gen.UShort, Gen.Byte).Sample(static (code, width) =>
        {
            var resource = PdfValue.FromInteger(width);
            var font = new PdfCodedTextLayerFont(resource, new() { [0x1F600] = 0, ['A'] = code }, [width], 1, 0);
            var expected = new byte[MappedCharacters * sizeof(ushort)];
            BinaryPrimitives.WriteUInt16BigEndian(expected.AsSpan(sizeof(ushort)), code);
            for (var length = 0; length <= expected.Length + 1; length++)
            {
                var target = new byte[length];
                var count = font.Encode(Word, target, out var extent);
                var written = Math.Min(length / sizeof(ushort) * sizeof(ushort), expected.Length);
                var advance = (written >= sizeof(ushort) ? width : 0) + (written == expected.Length && code == 0 ? width : 0);
                if (count != written || !target.AsSpan(0, count).SequenceEqual(expected.AsSpan(0, written)) || extent != new PdfTextExtent(advance, 0, advance))
                {
                    return false;
                }
            }

            return font.Resource.AsInt32() == width && Math.Abs(font.Ascent - 1) < float.Epsilon && Math.Abs(font.Descent) < float.Epsilon;
        });
}
