// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the subset prefix from short and long font names and ordered glyph identifiers.</summary>
public sealed class SubsetTagsFuzzTests
{
    /// <summary>A tag has six uppercase letters and a plus sign. Neither a similar prefix nor a different letter case is a tag.</summary>
    [Test]
    public void TagSyntaxAndStableOrdering() => Gen.Select(Gen.Byte, Gen.Int.Array[0, 0x10]).Sample(static (seed, glyphs) =>
    {
        var name = new string((char)(0x0100 + seed), seed + 1);
        var prefix = SubsetTags.Create(name, glyphs);
        var hash = 0xCBF29CE484222325UL;
        foreach (var value in Encoding.UTF8.GetBytes(name))
        {
            hash = (hash ^ value) * 0x100000001B3UL;
        }

        foreach (var glyph in glyphs)
        {
            foreach (var shift in new[] { 0, 0x08, 0x10, 0x18 })
            {
                hash = (hash ^ (byte)(glyph >> shift)) * 0x100000001B3UL;
            }
        }

        foreach (var c in prefix.AsSpan()[..^1])
        {
            if (c != 'A' + (int)(hash % 0x1A))
            {
                return false;
            }

            hash /= 0x1A;
        }

        return prefix.Length == 0x07 && prefix[^1] == '+' && SubsetTags.HasTag(prefix + name) && !SubsetTags.HasTag(prefix[..^1])
            && !SubsetTags.HasTag($"{prefix[..^1]}-") && !SubsetTags.HasTag($"@{prefix[1..]}") && !SubsetTags.HasTag($"a{prefix[1..]}");
    });
}
