// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace HyperPdfLibrary.Composition;

/// <summary>Reads the numbers, flags and command letters of SVG path data and point lists, which commas and white space separate.</summary>
/// <param name="text">The text.</param>
internal ref struct SvgNumberReader(string text)
{
    /// <summary>The text.</summary>
    private readonly ReadOnlySpan<char> _text = text;

    /// <summary>Where reading is.</summary>
    private int _position;

    /// <summary>Gets a value indicating whether all characters, including any separators already consumed, have been read.</summary>
    internal readonly bool AtEnd => _position == _text.Length;

    /// <summary>Skips white space and one comma.</summary>
    /// <returns><see langword="false"/> at the end of the text.</returns>
    internal bool SkipSeparators()
    {
        var comma = false;
        while (_position < _text.Length && (char.IsWhiteSpace(_text[_position]) || (!comma && _text[_position] == ',')))
        {
            comma |= _text[_position] == ',';
            _position++;
        }

        return _position < _text.Length;
    }

    /// <summary>Reads a path command letter.</summary>
    /// <param name="command">The letter.</param>
    /// <returns><see langword="true"/> when the next thing is a letter.</returns>
    internal bool TryReadCommand(out char command)
    {
        command = _position < _text.Length ? _text[_position] : '\0';
        if (!char.IsAsciiLetter(command) || command is 'e' or 'E')
        {
            return false;
        }

        _position++;
        return true;
    }

    /// <summary>Reads a number.</summary>
    /// <param name="value">The number.</param>
    /// <returns><see langword="false"/> when the next thing is not a number.</returns>
    internal bool TryReadNumber(out float value)
    {
        _ = SkipSeparators();
        var start = _position;
        var end = ScanNumber(start);
        if (end == start || !float.TryParse(_text[start..end], NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !float.IsFinite(value))
        {
            value = 0F;
            return false;
        }

        _position = end;
        return true;
    }

    /// <summary>Reads a point: two numbers.</summary>
    /// <param name="point">The point.</param>
    /// <returns><see langword="false"/> when the numbers are not there.</returns>
    internal bool TryReadPoint(out Vector2 point)
    {
        if (!TryReadNumber(out var x) || !TryReadNumber(out var y))
        {
            point = default;
            return false;
        }

        point = new(x, y);
        return true;
    }

    /// <summary>Reads an arc flag, which may run straight into the next number.</summary>
    /// <param name="flag">The flag.</param>
    /// <returns><see langword="false"/> when the next thing is not 0 or 1.</returns>
    internal bool TryReadFlag(out bool flag)
    {
        _ = SkipSeparators();
        flag = _position < _text.Length && _text[_position] == '1';
        if (_position >= _text.Length || _text[_position] is not ('0' or '1'))
        {
            return false;
        }

        _position++;
        return true;
    }

    /// <summary>Finds the end of a number.</summary>
    /// <param name="start">Where it starts.</param>
    /// <returns>The place after it.</returns>
    private readonly int ScanNumber(int start)
    {
        var i = SkipSign(start);
        var dot = false;
        while (i < _text.Length && (char.IsAsciiDigit(_text[i]) || (!dot && _text[i] == '.')))
        {
            dot |= _text[i] == '.';
            i++;
        }

        return ScanExponent(i);
    }

    /// <summary>Skips a plus or minus sign.</summary>
    /// <param name="i">Where the sign may be.</param>
    /// <returns>The place after the sign, or <paramref name="i"/> when there is none.</returns>
    private readonly int SkipSign(int i) => i < _text.Length && _text[i] is '+' or '-' ? i + 1 : i;

    /// <summary>Finds the end of a number's exponent, such as <c>e-3</c>.</summary>
    /// <param name="i">Where the exponent may start.</param>
    /// <returns>The place after the exponent, or <paramref name="i"/> when there is none.</returns>
    private readonly int ScanExponent(int i)
    {
        if (i + 1 >= _text.Length || _text[i] is not ('e' or 'E'))
        {
            return i;
        }

        var digits = SkipSign(i + 1);
        if (digits >= _text.Length || !char.IsAsciiDigit(_text[digits]))
        {
            return i;
        }

        while (digits < _text.Length && char.IsAsciiDigit(_text[digits]))
        {
            digits++;
        }

        return digits;
    }
}
