// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks standalone authentication ranges and the strict hex token occupying the omitted range.</summary>
public sealed class PdfMacStandaloneFuzzTests
{
    /// <summary>A range is two offset and length pairs, beginning at zero, with room for a token between them.</summary>
    [Test]
    public void RequiresTwoOrderedNonnegativeRanges() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (offset, length, useReal, overlap) =>
        {
            var end = offset + (overlap ? 0 : 1);
            var array = new PdfArray(null, [PdfValue.FromInteger(0), PdfValue.FromInteger(offset), PdfValue.FromInteger(end), useReal ? PdfValue.FromReal(length) : PdfValue.FromInteger(length)]);
            var result = PdfMacStandalone.ReadRange(array);
            var expected = !useReal && !overlap;
            if (result is not null && !result.AsSpan().SequenceEqual([0L, offset, end, length]))
            {
                return false;
            }

            array.SetAt(0, PdfValue.FromInteger(1));
            return (result is not null) == expected && PdfMacStandalone.ReadRange(array) is null && PdfMacStandalone.ReadRange(null) is null
                && PdfMacStandalone.ReadRange(new(null)) is null;
        });

    /// <summary>Exactly the selected gap is decoded. Its brackets, even digit count and size are mandatory.</summary>
    [Test]
    public void RecoversTheHexTokenFromItsGap() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (bytes, left, right, extra) =>
        {
            var text = $"x{(left ? '<' : '[')}{Convert.ToHexString(bytes)}{(extra ? "0" : string.Empty)}{(right ? '>' : ']')}z";
            using var file = new MemoryPdfByteSource(Encoding.ASCII.GetBytes(text));
            var token = PdfMacStandalone.ReadToken(file, 1, text.Length - 1);
            var expected = left && right && !extra && bytes.Length != 0;
            return (token is not null) == expected && (token is null || CryptographicOperations.FixedTimeEquals(bytes, token))
                && PdfMacStandalone.ReadToken(file, 0, long.MaxValue) is null;
        });
}
