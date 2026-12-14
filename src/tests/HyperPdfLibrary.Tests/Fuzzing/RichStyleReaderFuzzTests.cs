// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks equivalent CSS encodings and that a malformed declaration preserves the inherited style.</summary>
public sealed class RichStyleReaderFuzzTests
{
    /// <summary>Points in a CSS pixel.</summary>
    private const float PointsPerPixel = 0.75F;

    /// <summary>The values of the named colours the rich text subset accepts.</summary>
    private static readonly Dictionary<string, int> Colors = new(StringComparer.Ordinal)
    {
        ["black"] = 0x000000, ["white"] = 0xFFFFFF, ["red"] = 0xFF0000, ["green"] = 0x008000, ["blue"] = 0x0000FF,
        ["yellow"] = 0xFFFF00, ["gray"] = 0x808080, ["grey"] = 0x808080, ["silver"] = 0xC0C0C0, ["maroon"] = 0x800000,
        ["navy"] = 0x000080, ["purple"] = 0x800080, ["teal"] = 0x008080, ["olive"] = 0x808000, ["lime"] = 0x00FF00,
        ["aqua"] = 0x00FFFF, ["fuchsia"] = 0xFF00FF, ["orange"] = 0xFFA500,
    };

    /// <summary>Named colours agree with hex and decimal channels, independent of the spelling's case.</summary>
    [Test]
    public void EquivalentColorsAgree() =>
        Gen.Select(Gen.Bool, Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (upper, red, green, blue) =>
        {
            foreach (var pair in Colors)
            {
                var name = upper ? pair.Key.ToUpperInvariant() : pair.Key;
                if (!RichStyleReader.TryReadColor(name, out var color) || color != pair.Value || RichStyleReader.TryReadColor(new string('z', name.Length), out _))
                {
                    return false;
                }
            }

            var hex = string.Create(CultureInfo.InvariantCulture, $"#{red:X2}{green:X2}{blue:X2}");
            var rgb = string.Create(CultureInfo.InvariantCulture, $"RGB({red}, {green}, {blue})");
            return RichStyleReader.TryReadColor(hex, out var encoded) && RichStyleReader.TryReadColor(rgb, out var channels) && encoded == channels
                && !RichStyleReader.TryReadColor("not-a-colour", out _)
                && !RichStyleReader.TryReadColor("rgb(0,0", out _) && !RichStyleReader.TryReadColor("rgb(0,0)", out _) && !RichStyleReader.TryReadColor("rgb(0,0,0,0)", out _)
                && !RichStyleReader.TryReadColor("rgb(256,0,0)", out _) && !RichStyleReader.TryReadColor("rgb(-1,0,0)", out _) && !RichStyleReader.TryReadColor("#zz0", out _);
        });

    /// <summary>Only complete unit suffixes change a size. Invalid styles leave a previously valid size and colour alone.</summary>
    [Test]
    public void SizesRequireACompleteSupportedUnit() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (offset, pixels) =>
        {
            var size = offset + 1;
            var dimension = string.Create(CultureInfo.InvariantCulture, $"{size}{(pixels ? "PX" : "PT")}");
            var expected = pixels ? size * PointsPerPixel : size;
            var style = RichStyleReader.Apply($"font-size:{dimension};color:#fff;font-size:3p;color:#q", RichStyle.None);
            if (!RichStyleReader.TryReadSize(dimension, out var actual) || Math.Abs(actual - expected) > 0 || Math.Abs(style.Size - expected) > 0 || style.Color != 0xFFFFFF)
            {
                return false;
            }

            string[] invalid = ["0", "-1", "1p", "9ptx", "1ex", "1e1000", "NaN"];
            return Array.TrueForAll(invalid, static text => !RichStyleReader.TryReadSize(text, out _));
        });

    /// <summary>Longhand, shorthand and fallback families agree on the style attributes they both describe.</summary>
    [Test]
    public void FontShorthandAndLonghandAgree() =>
        Gen.Select(Gen.OneOf("monospace", "Times", "sans-serif", "Arial"), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (family, bold, italic, spaces) =>
        {
            var weight = bold ? "bold" : "normal";
            var slant = italic ? "oblique" : "normal";
            var shorthand = RichStyleReader.Apply($"font: {weight}  {slant}  12pt {family}", RichStyle.None);
            var longhand = RichStyleReader.Apply($"font-family:'{family}', Helvetica;font-weight:{(bold ? "600" : "400")};font-style:{slant};font-size:12", RichStyle.None);
            var numeric = RichStyleReader.Apply($"font: {(bold ? "700" : "400")} {slant} 12pt {family}", RichStyle.None with { Bold = true, Italic = true });
            if (shorthand != longhand || numeric != longhand || shorthand.Bold != bold || shorthand.Italic != italic)
            {
                return false;
            }

            var style = RichStyleReader.Apply($"xfa-spacerun:{(spaces ? "yes" : "no")};text-decoration:underline line-through;text-align:center", longhand);
            var left = RichStyleReader.Apply("text-align:justify;text-align:left;text-align:unknown;font-family:;font:normal", style);
            string[] properties = ["x", "xxxx", "xxxxx", "xxxxxxxxx", "xxxxxxxxxx", "xxxxxxxxxxx", "xxxxxxxxxxxx", "xxxxxxxxxxxxxxx"];
            return Array.TrueForAll(properties, key => RichStyleReader.Apply($"{key}:blue", style) == style) && left.Alignment == 0 && left.Family == RichFamily.Inherit
                && style.Alignment == 1 && style.KeepSpaces == spaces && style.Underline && style.StrikeOut
                && RichStyleReader.Apply("font-weight:bolder", style).Bold && !RichStyleReader.Apply("font-weight:boldface", style).Bold;
        });
}
