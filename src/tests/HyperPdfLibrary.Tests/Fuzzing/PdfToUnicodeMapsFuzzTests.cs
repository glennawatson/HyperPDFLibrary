// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Fonts.CMaps;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks two-byte annotation font maps against an independent CMap reader.</summary>
public sealed class PdfToUnicodeMapsFuzzTests
{
    /// <summary>A run longer than one bfchar block.</summary>
    private const int Run = 120;

    /// <summary>Room for a small sequence of Unicode characters.</summary>
    private const int Characters = 8;

    /// <summary>The number of generated maps.</summary>
    private const int Samples = 24;

    /// <summary>Mappings preserve surrogate pairs and multiple characters. Null and empty entries have no mapping.</summary>
    [Test]
    public void MapPreservesSparseAndDenseText() =>
        Gen.Select(Gen.OneOf("𝄞", "AB", "Ω"), Gen.Byte, Gen.Bool).Sample(
            static (word, offset, sparse) =>
            {
                var texts = new string?[Run + offset + 1];
                if (!sparse)
                {
                    Array.Fill(texts, word, offset, Run);
                }

                texts[offset] = string.Empty;
                var map = ToUnicodeMap.Parse(PdfToUnicodeMaps.Write(texts));
                Span<char> buffer = stackalloc char[Characters];
                for (var code = 0; code < texts.Length; code++)
                {
                    if (map.TryGetUnicode(code, buffer, out var written) != !string.IsNullOrEmpty(texts[code]) || !buffer[..written].SequenceEqual(texts[code]))
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>Source codes cannot wrap to the start of the two-byte code space.</summary>
    /// <returns>The property checks.</returns>
    [Test]
    public Task RejectsOutOfRangeSourceCodes() =>
        Gen.Byte.SampleAsync(
            static async extra =>
            {
                var texts = new string?[ushort.MaxValue + 1 + 1 + extra];
                texts[^1] = "Last";
                await Assert.That(() => PdfToUnicodeMaps.Write(texts)).Throws<ArgumentOutOfRangeException>();
            },
            iter: Samples);
}
