// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks character properties and reversible mirror pairs in the Basic Multilingual Plane.</summary>
public sealed class TextUnicodeFuzzTests
{
    /// <summary>CJK spacing rules include each band's endpoints and not the neighbouring gaps.</summary>
    [Test]
    public void CjkRangesMatchSpacingRules() => Gen.Char.Sample(static value =>
    {
        ReadOnlySpan<char> endpoints = ['\u3000', '\u30FF', '\u3400', '\u9FFF', '\uF900', '\uFAFF', '\uFF00', '\uFFEF'];
        var inside = false;
        for (var i = 0; i < endpoints.Length; i += 1 + 1)
        {
            var start = endpoints[i];
            var end = endpoints[i + 1];
            if (!TextUnicode.IsCjk(start) || !TextUnicode.IsCjk(end) || TextUnicode.IsCjk((char)(start - 1)) || TextUnicode.IsCjk((char)(end + 1)))
            {
                return false;
            }

            inside |= value >= start && value <= end;
        }

        return TextUnicode.IsCjk(value) == inside;
    });

    /// <summary>Presentation forms have bounded decompositions and mirrored characters mirror back.</summary>
    [Test]
    public void CharacterPropertiesMatchTheirDefinitions() => Gen.Char.Sample(static candidate =>
    {
        Span<char> parts = stackalloc char[TextUnicode.MaxDecomposition];
        ReadOnlySpan<char> characters = [candidate, 'A', 'ﬃ', '(', ')', '\u0301', 'ि', '\u20DD', '_', '\u0001', '\t', '\r', '\n', '\uFEFF', '\uFFFE', '\uFFFF'];
        foreach (var value in characters)
        {
            var length = TextUnicode.Decompose(value, parts);
            var category = char.GetUnicodeCategory(value);
            var hidden = value is '\uFEFF' or '\uFFFE' or '\uFFFF' || (char.IsControl(value) && value is not ('\n' or '\r' or '\t'));
            var mark = category is UnicodeCategory.SpacingCombiningMark or UnicodeCategory.NonSpacingMark;
            if (length > parts.Length || parts[..length].Contains(value) || TextUnicode.GetMirror(TextUnicode.GetMirror(value)) != value
                || !Enum.IsDefined(TextUnicode.GetClass(value)) || TextUnicode.IsHidden(value) != hidden || TextUnicode.IsCombiningMark(value) != (category == UnicodeCategory.NonSpacingMark)
                || TextUnicode.IsMark(value) != (mark || category == UnicodeCategory.EnclosingMark) || TextUnicode.IsWordChar(value) != (char.IsLetterOrDigit(value) || value == '_' || mark))
            {
                return false;
            }
        }

        return true;
    });
}
