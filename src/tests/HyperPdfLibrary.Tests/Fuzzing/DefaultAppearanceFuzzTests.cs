// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Redaction;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks size and colour operands in redaction default appearances.</summary>
public sealed class DefaultAppearanceFuzzTests
{
    /// <summary>Writing an RGB colour preserves every channel, or selects black for the default colour.</summary>
    [Test]
    public void WriterPreservesSizeAndRgb() =>
        Gen.Select(Gen.UInt, Gen.Bool, Gen.Byte).Sample(static (bits, explicitColor, size) =>
        {
            uint? color = explicitColor ? bits & 0xFFFFFFU : null;
            DefaultAppearance.Read(DefaultAppearance.Write(size, color), out var actualSize, out var actualColor);
            return Math.Abs(actualSize - size) < float.Epsilon && actualColor == (color ?? 0);
        });

    /// <summary>Gray and black-ink components agree, and invalid operators never supply an infinite size or a colour.</summary>
    [Test]
    public void ReadsOnlyFiniteOperands() =>
        Gen.Select(Gen.Byte, Gen.OneOf("nan", "1e200", "bad", "Infinity")).Sample(static (level, invalid) =>
        {
            var fraction = level / (double)byte.MaxValue;
            var expected = level * 0x010101U;
            DefaultAppearance.Read(string.Create(CultureInfo.InvariantCulture, $"g Tf /F {level} Tf /F {invalid} Tf {fraction:R} g"), out var size, out var gray);
            DefaultAppearance.Read(string.Create(CultureInfo.InvariantCulture, $"0 0 0 {1 - fraction:R} k"), out _, out var cmyk);
            DefaultAppearance.Read($"0 {invalid} 1 rg", out _, out var invalidRgb);
            return Math.Abs(size - level) < float.Epsilon && gray == expected && cmyk == expected && invalidRgb is null;
        });
}
