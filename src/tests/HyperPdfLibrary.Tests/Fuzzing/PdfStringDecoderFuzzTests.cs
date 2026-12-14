// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Syntax;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks line end handling at literal string boundaries.</summary>
public sealed class PdfStringDecoderFuzzTests
{
    /// <summary>CR and CRLF each represent one line end, and an escaped line end contributes no bytes.</summary>
    [Test]
    public void LiteralLineEndings() =>
        Gen.Byte[(byte)'A', (byte)'Z'].Sample(static letter =>
        {
            byte[] source = [letter, .. "\r\n"u8, letter, (byte)'\r', letter, .. "\\\r\n"u8, letter, .. "\\\r"u8, letter, .. "\\\n\r"u8];
            byte[] expected = [letter, (byte)'\n', letter, (byte)'\n', letter, letter, letter, (byte)'\n'];
            var buffer = new byte[source.Length];
            var count = PdfStringDecoder.DecodeLiteral(source, buffer);
            return buffer.AsSpan(0, count).SequenceEqual(expected) && PdfStringDecoder.DecodeLiteral("\\\r"u8, buffer) == 0
                && PdfStringDecoder.DecodeLiteral("\\"u8, buffer) == 0;
        });
}
