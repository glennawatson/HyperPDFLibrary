// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the strict byte-oriented MAC token syntax against the framework hexadecimal conversion.</summary>
public sealed class PdfMacHexFuzzTests
{
    /// <summary>Encoding always uses capitals. Decoding accepts either case but not an unmatched digit.</summary>
    [Test]
    public void ParsesBothCasesAndWritesUpperCase() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var digits = new byte[bytes.Length * PdfMacHex.DigitsPerByte];
            PdfMacHex.Encode(bytes, digits);
            var restored = new byte[bytes.Length];
            return Encoding.ASCII.GetString(digits) == Convert.ToHexString(bytes)
                && PdfMacHex.TryDecode(digits, restored) && bytes.AsSpan().SequenceEqual(restored)
                && PdfMacHex.TryDecode(Encoding.ASCII.GetBytes(Convert.ToHexStringLower(bytes)), restored) && bytes.AsSpan().SequenceEqual(restored)
                && !PdfMacHex.TryDecode([.. digits, (byte)'0'], restored);
        });

    /// <summary>Neither whitespace nor arbitrary non-ASCII bytes are digits in either nibble position.</summary>
    [Test]
    public void AcceptsExactlyHexDigitPairs() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (high, low) =>
        {
            Span<byte> value = stackalloc byte[1];
            return PdfMacHex.TryDecode([high, low], value) == (char.IsAsciiHexDigit((char)high) && char.IsAsciiHexDigit((char)low));
        });
}
