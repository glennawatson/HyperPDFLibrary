// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts.CMaps;
using HyperPdfLibrary.Redaction;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks redaction of character maps against the original Unicode mapping for every retained code.</summary>
public sealed class ToUnicodeWriterFuzzTests
{
    /// <summary>The high end of the small single-byte code space.</summary>
    private const int LastCode = 10;

    /// <summary>The number of samples with a long four-byte code range.</summary>
    private const int Samples = 16;

    /// <summary>The output drops exactly the requested codes from single, sequential and array-valued mappings.</summary>
    [Test]
    public void RetainedMappingsKeepTheirOriginalText() =>
        Gen.Select(Gen.Int[0, LastCode].Array[0, LastCode], Gen.Bool).Sample(static (selection, space) =>
        {
            const string body = "/Version <31> def 2 beginbfchar <00> <000A> <01> <0031> endbfchar 2 beginbfrange <02> <06> <00FE> <07> <0A> [<0041> <0062> <0073> <0074>] endbfrange";
            var source = Encoding.ASCII.GetBytes(space ? $"1 begincodespacerange <00> <FF> endcodespacerange {body}" : body);
            var removed = selection.ToHashSet();
            var rewritten = ToUnicodeWriter.Remove(source, removed, out var dropped);
            if (dropped != removed.Count || (rewritten is null) != (dropped == 0))
            {
                return false;
            }

            var original = ToUnicodeMap.Parse(source);
            var result = ToUnicodeMap.Parse(rewritten ?? source);
            for (var code = 0; code <= LastCode; code++)
            {
                if (!original.TryGetCodePoint(code, out var before) || result.TryGetCodePoint(code, out var after) == removed.Contains(code)
                    || (!removed.Contains(code) && before != after))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Removing an early character from a four-byte range preserves mappings above the signed integer boundary.</summary>
    [Test]
    public void FourByteSourceRangesKeepBothEnds() =>
        Gen.Byte.Sample(
            static offset =>
            {
                const long start = 0x7FFFFFF0;
                const long end = 0x80001020;
                var removed = start + offset + 1;
                var source = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"1 beginbfrange <{start:X8}> <{end:X8}> <0041> endbfrange"));
                var rewritten = ToUnicodeWriter.Remove(source, [unchecked((int)removed)], out var dropped);
                if (rewritten is null || dropped != 1)
                {
                    return false;
                }

                var text = Encoding.ASCII.GetString(rewritten);
                return text.Contains(string.Create(CultureInfo.InvariantCulture, $"<{removed + 1:X8}> <{end:X8}>"), StringComparison.Ordinal)
                    && text.Contains("<7FFFFFF0>", StringComparison.Ordinal);
            },
            iter: Samples);
}
