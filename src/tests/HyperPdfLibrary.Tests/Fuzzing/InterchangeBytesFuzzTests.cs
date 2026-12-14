// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using CsCheck;
using HyperPdfLibrary.Interchange;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks reading the text and compressed data that XFDF can use to carry file attachments.</summary>
public sealed class InterchangeBytesFuzzTests
{
    /// <summary>Whitespace around hexadecimal and base64 data does not affect decoded bytes. Invalid digits do not produce partial data.</summary>
    [Test]
    public void TextEncodingsPreserveBytes() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var hex = Convert.ToHexString(bytes);
            var base64 = Convert.ToBase64String(bytes);
            using var compressed = new MemoryStream();
            using (var encoder = new ZLibStream(compressed, CompressionLevel.Fastest, true))
            {
                encoder.Write(bytes);
            }

            return InterchangeBytes.DecodeHex($"\n{hex}\t") is { } decoded && bytes.AsSpan().SequenceEqual(decoded)
                && InterchangeBytes.DecodeBase64($" {base64}\n") is { } binary && bytes.AsSpan().SequenceEqual(binary)
                && InterchangeBytes.DecodeHex($"{hex}F") is null && InterchangeBytes.DecodeHex($"{hex}X0") is null
                && InterchangeBytes.DecodeBase64($"{base64}!") is null && bytes.AsSpan().SequenceEqual(InterchangeBytes.Inflate(compressed.ToArray()));
        });
}
