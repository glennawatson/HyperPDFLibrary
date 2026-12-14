// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace HyperPdfLibrary.Content;

/// <summary>
/// Finds the end of an array operand by jumping between the few bytes that can change its nesting, instead of reading
/// every number, name and string in it as a token; the array is read again, token by token, only if an operator needs its
/// items. Anything unusual (a missing end, or nesting that closes with <c>&gt;&gt;</c>) is left to the token reader.
/// </summary>
internal static class ArrayScanner
{
    /// <summary>The bytes taken by a backslash and the byte it escapes, or by a double bracket.</summary>
    private const int Pair = 2;

    /// <summary>The bytes that open or close a nesting level, start a string, or start a comment.</summary>
    private static readonly SearchValues<byte> Structural = SearchValues.Create("()<>[]%"u8);

    /// <summary>The bytes that matter inside a literal string.</summary>
    private static readonly SearchValues<byte> StringStructural = SearchValues.Create("()\\"u8);

    /// <summary>The bytes that end a comment.</summary>
    private static readonly SearchValues<byte> LineEnds = SearchValues.Create("\r\n"u8);

    /// <summary>Finds the closing bracket of an array.</summary>
    /// <param name="content">The content.</param>
    /// <param name="start">The offset just after the opening bracket.</param>
    /// <param name="close">Receives the offset of the closing bracket.</param>
    /// <returns><see langword="true"/> when the array ends in a plain closing bracket.</returns>
    internal static bool TryFindEnd(ReadOnlySpan<byte> content, int start, out int close)
    {
        close = 0;
        var depth = 1;
        var i = start;
        while (i < content.Length)
        {
            var step = content[i..].IndexOfAny(Structural);
            if (step < 0)
            {
                return false;
            }

            i += step;
            if (content[i] == (byte)']')
            {
                depth--;
                if (depth == 0)
                {
                    close = i;
                    return true;
                }

                i++;
                continue;
            }

            // A stray string delimiter or dictionary end needs the token reader's recovery, as a string that never ends does.
            i = SkipElement(content, i, ref depth);
            if (i < 0)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Steps over a string, a comment or an opening bracket inside an array.</summary>
    /// <param name="content">The content.</param>
    /// <param name="at">The offset of a byte of <see cref="Structural"/> other than the closing bracket.</param>
    /// <param name="depth">The array nesting, raised by an opening bracket.</param>
    /// <returns>The offset after the element, or -1 for a stray delimiter, a dictionary or an unfinished string.</returns>
    private static int SkipElement(ReadOnlySpan<byte> content, int at, ref int depth)
    {
        var current = content[at];
        if (current == (byte)'(')
        {
            return SkipString(content, at + 1);
        }

        if (current == (byte)'<')
        {
            return SkipAngle(content, at);
        }

        if (current == (byte)'%')
        {
            var end = content[at..].IndexOfAny(LineEnds);
            return end < 0 ? content.Length : at + end;
        }

        if (current != (byte)'[')
        {
            return -1;
        }

        depth++;
        return at + 1;
    }

    /// <summary>Skips a literal string, whose parentheses nest and whose backslash escapes the byte after it.</summary>
    /// <param name="content">The content.</param>
    /// <param name="start">The offset just after the opening parenthesis.</param>
    /// <returns>The offset after the closing parenthesis, or -1 when the string does not end.</returns>
    private static int SkipString(ReadOnlySpan<byte> content, int start)
    {
        var level = 1;
        var i = start;
        while (i < content.Length)
        {
            var step = content[i..].IndexOfAny(StringStructural);
            if (step < 0)
            {
                return -1;
            }

            i += step;
            if (content[i] == (byte)'\\')
            {
                i += Pair;
                continue;
            }

            level += content[i] == (byte)'(' ? 1 : -1;
            i++;
            if (level == 0)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Skips a hexadecimal string. The token reader checks that a dictionary ends with its own delimiter.</summary>
    /// <param name="content">The content.</param>
    /// <param name="at">The offset of the <c>&lt;</c>.</param>
    /// <returns>The offset after the string, or -1 for a dictionary or unfinished string.</returns>
    private static int SkipAngle(ReadOnlySpan<byte> content, int at)
    {
        if (at + 1 < content.Length && content[at + 1] == (byte)'<')
        {
            return -1;
        }

        var end = content[(at + 1)..].IndexOf((byte)'>');
        return end < 0 ? -1 : at + 1 + end + 1;
    }
}
