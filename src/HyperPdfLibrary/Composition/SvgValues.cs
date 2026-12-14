// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace HyperPdfLibrary.Composition;

/// <summary>Reads SVG lengths, colours and transform lists.</summary>
internal static class SvgValues
{
    /// <summary>The start of a colour given as red, green and blue numbers.</summary>
    private const string RgbStart = "rgb(";

    /// <summary>The millimetres in a centimetre.</summary>
    private const float MillimetresPerCentimetre = 10F;

    /// <summary>The numbers of a translate or scale that names both axes.</summary>
    private const int BothAxes = 2;

    /// <summary>The user units, which are CSS pixels, in an inch.</summary>
    private const float PixelsPerInch = 96F;

    /// <summary>The millimetres in an inch.</summary>
    private const float MillimetresPerInch = 25.4F;

    /// <summary>The points in an inch.</summary>
    private const float PointsPerInch = 72F;

    /// <summary>The points in a pica.</summary>
    private const float PointsPerPica = 12F;

    /// <summary>The parts in a whole for a percentage.</summary>
    private const float Hundred = 100F;

    /// <summary>The most a colour channel is.</summary>
    private const float ChannelMax = 255F;

    /// <summary>The degrees in a half turn.</summary>
    private const float HalfTurnDegrees = 180F;

    /// <summary>The length of a short hex colour such as <c>#abc</c>.</summary>
    private const int ShortHex = 3;

    /// <summary>The length of a long hex colour such as <c>#aabbcc</c>.</summary>
    private const int LongHex = 6;

    /// <summary>The numbers of a matrix transform.</summary>
    private const int MatrixValues = 6;

    /// <summary>The bits of a hex digit.</summary>
    private const int HexBits = 4;

    /// <summary>The value of a doubled short hex digit, such as <c>a</c> for <c>aa</c>.</summary>
    private const int ShortHexScale = 17;

    /// <summary>The index of the last matrix value.</summary>
    private const int LastMatrixValue = 5;

    /// <summary>The index of the fourth matrix value.</summary>
    private const int FourthValue = 3;

    /// <summary>The index of the fifth matrix value.</summary>
    private const int FifthValue = 4;

    /// <summary>The colours SVG and CSS name that drawings use most, as red, green and blue from 0 to 255.</summary>
    private static readonly Dictionary<string, int> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = 0x000000, ["white"] = 0xFFFFFF, ["red"] = 0xFF0000, ["lime"] = 0x00FF00, ["blue"] = 0x0000FF,
        ["yellow"] = 0xFFFF00, ["cyan"] = 0x00FFFF, ["aqua"] = 0x00FFFF, ["magenta"] = 0xFF00FF, ["fuchsia"] = 0xFF00FF,
        ["silver"] = 0xC0C0C0, ["gray"] = 0x808080, ["grey"] = 0x808080, ["maroon"] = 0x800000, ["olive"] = 0x808000,
        ["green"] = 0x008000, ["purple"] = 0x800080, ["teal"] = 0x008080, ["navy"] = 0x000080, ["orange"] = 0xFFA500,
        ["darkgray"] = 0xA9A9A9, ["darkgrey"] = 0xA9A9A9, ["lightgray"] = 0xD3D3D3, ["lightgrey"] = 0xD3D3D3, ["dimgray"] = 0x696969,
        ["gold"] = 0xFFD700, ["pink"] = 0xFFC0CB, ["brown"] = 0xA52A2A, ["darkblue"] = 0x00008B, ["darkred"] = 0x8B0000,
        ["darkgreen"] = 0x006400, ["lightblue"] = 0xADD8E6, ["skyblue"] = 0x87CEEB, ["steelblue"] = 0x4682B4, ["royalblue"] = 0x4169E1,
        ["crimson"] = 0xDC143C, ["tomato"] = 0xFF6347, ["coral"] = 0xFF7F50, ["salmon"] = 0xFA8072, ["indigo"] = 0x4B0082,
        ["violet"] = 0xEE82EE, ["tan"] = 0xD2B48C, ["beige"] = 0xF5F5DC, ["ivory"] = 0xFFFFF0, ["khaki"] = 0xF0E68C,
        ["whitesmoke"] = 0xF5F5F5, ["gainsboro"] = 0xDCDCDC, ["slategray"] = 0x708090, ["darkorange"] = 0xFF8C00, ["forestgreen"] = 0x228B22,
    };

    /// <summary>Reads a length in user units.</summary>
    /// <param name="text">The length, such as <c>12</c>, <c>4mm</c> or <c>50%</c>.</param>
    /// <param name="reference">The length 100% is.</param>
    /// <param name="fontSize">The font size 1em is.</param>
    /// <param name="value">The length.</param>
    /// <returns><see langword="false"/> when the text is not a length.</returns>
    internal static bool TryReadLength(string? text, float reference, float fontSize, out float value)
    {
        value = 0F;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var span = text.AsSpan().Trim();
        var unitStart = span.Length;
        while (unitStart > 0 && (char.IsAsciiLetter(span[unitStart - 1]) || span[unitStart - 1] == '%'))
        {
            unitStart--;
        }

        if (!float.TryParse(span[..unitStart], NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !float.IsFinite(number))
        {
            return false;
        }

        value = number * GetUnitScale(span[unitStart..], reference, fontSize);
        return float.IsFinite(value);
    }

    /// <summary>Reads a colour.</summary>
    /// <param name="text">The colour, such as <c>#a0c</c>, <c>#aa00cc</c>, <c>rgb(10, 20, 30)</c> or a name.</param>
    /// <param name="color">The colour as red, green and blue from 0 to 1.</param>
    /// <returns><see langword="false"/> when the text is not a colour this reader knows.</returns>
    internal static bool TryReadColor(string text, out Vector3 color)
    {
        color = Vector3.Zero;
        var trimmed = text.Trim();
        if (trimmed.StartsWith('#'))
        {
            return TryReadHex(trimmed.AsSpan(1), out color);
        }

        if (trimmed.StartsWith(RgbStart, StringComparison.OrdinalIgnoreCase) && trimmed.EndsWith(')'))
        {
            return TryReadRgb(trimmed[RgbStart.Length..^1], out color);
        }

        if (!Named.TryGetValue(trimmed, out var packed))
        {
            return false;
        }

        color = Unpack(packed);
        return true;
    }

    /// <summary>Reads a transform list.</summary>
    /// <param name="text">The list, such as <c>translate(10 20) rotate(45)</c>.</param>
    /// <param name="transform">The transform from the element's user space to its parent's.</param>
    /// <returns><see langword="false"/> when part of the list could not be read; the parts before it are kept.</returns>
    internal static bool TryReadTransform(string? text, out Matrix3x2 transform)
    {
        transform = Matrix3x2.Identity;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var rest = text.AsSpan();
        Span<float> values = stackalloc float[MatrixValues];
        while (!rest.Trim().IsEmpty)
        {
            rest = rest.TrimStart(" \t\r\n,");
            var open = rest.IndexOf('(');
            var close = rest.IndexOf(')');
            if (open <= 0 || close < open)
            {
                return false;
            }

            var count = ReadNumbers(rest[(open + 1)..close], values);
            if (count < 0 || !TryCreate(rest[..open].Trim(), values[..count], out var step))
            {
                return false;
            }

            transform = step * transform;
            rest = rest[(close + 1)..];
        }

        return true;
    }

    /// <summary>Reads the numbers of a point list, such as a polygon's.</summary>
    /// <param name="text">The list.</param>
    /// <returns>The numbers.</returns>
    internal static List<float> ReadNumberList(string? text)
    {
        var numbers = new List<float>();
        if (text is null)
        {
            return numbers;
        }

        var reader = new SvgNumberReader(text);
        while (reader.TryReadNumber(out var number))
        {
            numbers.Add(number);
        }

        return numbers;
    }

    /// <summary>Gets how many user units one of a unit is.</summary>
    /// <param name="unit">The unit, or empty for user units.</param>
    /// <param name="reference">The length 100% is.</param>
    /// <param name="fontSize">The font size 1em is.</param>
    /// <returns>The scale, or <see cref="float.NaN"/> for a unit this reader does not know.</returns>
    private static float GetUnitScale(ReadOnlySpan<char> unit, float reference, float fontSize) => unit switch
    {
        "" or "px" => 1F,
        "%" => reference / Hundred,
        "pt" => PixelsPerInch / PointsPerInch,
        "pc" => PixelsPerInch * PointsPerPica / PointsPerInch,
        "mm" => PixelsPerInch / MillimetresPerInch,
        "cm" => PixelsPerInch * MillimetresPerCentimetre / MillimetresPerInch,
        "in" => PixelsPerInch,
        "em" => fontSize,
        _ => float.NaN,
    };

    /// <summary>Reads a hex colour.</summary>
    /// <param name="hex">The digits after the <c>#</c>.</param>
    /// <param name="color">The colour.</param>
    /// <returns><see langword="false"/> when the digits are not a colour.</returns>
    private static bool TryReadHex(ReadOnlySpan<char> hex, out Vector3 color)
    {
        color = Vector3.Zero;
        if ((hex.Length != ShortHex && hex.Length != LongHex) || !int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        if (hex.Length == LongHex)
        {
            color = Unpack(value);
            return true;
        }

        color = new Vector3((value >> (HexBits + HexBits)) & 0xF, (value >> HexBits) & 0xF, value & 0xF) * ShortHexScale / ChannelMax;
        return true;
    }

    /// <summary>Reads the channels of an <c>rgb(...)</c> colour.</summary>
    /// <param name="channels">The text between the brackets.</param>
    /// <param name="color">The colour.</param>
    /// <returns><see langword="false"/> when there are not three channels.</returns>
    private static bool TryReadRgb(string channels, out Vector3 color)
    {
        color = Vector3.Zero;
        var parts = channels.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != ShortHex)
        {
            return false;
        }

        Span<float> values = stackalloc float[ShortHex];
        for (var i = 0; i < ShortHex; i++)
        {
            var percent = parts[i].EndsWith('%');
            if (!float.TryParse(percent ? parts[i][..^1] : parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !float.IsFinite(value))
            {
                return false;
            }

            values[i] = Math.Clamp(percent ? value / Hundred : value / ChannelMax, 0F, 1F);
        }

        color = new(values[0], values[1], values[2]);
        return true;
    }

    /// <summary>Unpacks a colour from 0xRRGGBB.</summary>
    /// <param name="packed">The packed colour.</param>
    /// <returns>The colour as red, green and blue from 0 to 1.</returns>
    private static Vector3 Unpack(int packed) => new Vector3((packed >> 16) & 0xFF, (packed >> 8) & 0xFF, packed & 0xFF) / ChannelMax;

    /// <summary>Reads the numbers between a transform's brackets.</summary>
    /// <param name="text">The text.</param>
    /// <param name="values">Receives up to six numbers.</param>
    /// <returns>The count read, or -1 for an invalid or extra argument.</returns>
    private static int ReadNumbers(ReadOnlySpan<char> text, Span<float> values)
    {
        var reader = new SvgNumberReader(text.ToString());
        var count = 0;
        while (reader.TryReadNumber(out var value))
        {
            if (count == values.Length)
            {
                return -1;
            }

            values[count] = value;
            count++;
        }

        return reader.AtEnd ? count : -1;
    }

    /// <summary>Makes the matrix of one transform function.</summary>
    /// <param name="name">The function's name.</param>
    /// <param name="v">Its numbers.</param>
    /// <param name="step">The matrix.</param>
    /// <returns><see langword="false"/> for a function this reader does not know or with the wrong count of numbers.</returns>
    private static bool TryCreate(ReadOnlySpan<char> name, ReadOnlySpan<float> v, out Matrix3x2 step)
    {
        var both = v.Length == BothAxes;
        var angle = v.IsEmpty ? 0F : v[0] * MathF.PI / HalfTurnDegrees;
        Matrix3x2? made = name switch
        {
            "matrix" when v.Length == MatrixValues => new Matrix3x2(v[0], v[1], v[2], v[FourthValue], v[FifthValue], v[LastMatrixValue]),
            "translate" when v.Length is 1 or BothAxes => Matrix3x2.CreateTranslation(v[0], both ? v[1] : 0F),
            "scale" when v.Length is 1 or BothAxes => Matrix3x2.CreateScale(v[0], both ? v[1] : v[0]),
            "rotate" when v.Length is 1 or ShortHex => Matrix3x2.CreateRotation(angle, v.Length == 1 ? Vector2.Zero : new(v[1], v[2])),
            "skewX" when v.Length == 1 => Matrix3x2.CreateSkew(angle, 0F),
            "skewY" when v.Length == 1 => Matrix3x2.CreateSkew(0F, angle),
            _ => null,
        };
        step = made ?? Matrix3x2.Identity;
        return made.HasValue;
    }
}
