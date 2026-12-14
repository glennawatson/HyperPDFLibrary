// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Content;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that only a closing bracket outside strings and comments can finish a PDF array operand.</summary>
public sealed class ArrayScannerFuzzTests
{
    /// <summary>An array may contain nested arrays, bracket bytes in strings, comments and escaped parentheses.</summary>
    [Test]
    public void FindsOnlyTheOuterBracket() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte, Gen.OneOf("\r", "\n", "\r\n")).Sample(static (bytes, levels, newline) =>
        {
            var hex = Convert.ToHexString(bytes);
            var inner = $"{new string('[', levels)}<{hex}> (a(b)\\)[]c) % ] <{newline}{new string(']', levels)}";
            var data = Encoding.ASCII.GetBytes($"q [{inner}] TJ");
            const int Start = 3;
            return ArrayScanner.TryFindEnd(data, Start, out var close) && close == Start + inner.Length;
        });

    /// <summary>Broken operands fall back to the token reader rather than being mistaken for a complete array.</summary>
    [Test]
    public void DoesNotTreatAStringDelimiterAsAnArrayEnd() =>
        Gen.Select(Gen.Byte, Gen.OneOf(")", ">", "<", "<dead", "(abc", "(x\\", "%]", "<< /X 1 >>", "<< /X 1 ]]", " ")).Sample(static (prefix, tail) =>
        {
            var data = Encoding.ASCII.GetBytes($"{new string(' ', prefix)}{tail}");
            return !ArrayScanner.TryFindEnd(data, 0, out _);
        });
}
