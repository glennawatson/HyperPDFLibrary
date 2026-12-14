// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks family and style extraction for names with and without PostScript suffixes.</summary>
public sealed class ParsedFontNameFuzzTests
{
    /// <summary>A style follows the family, and a PostScript suffix is removed only when a family precedes it.</summary>
    [Test]
    public void WordsPreserveFamily() => Gen.Select(Gen.Byte, Gen.OneOf("MT", "PS", "PSMT")).Sample(static (seed, suffix) =>
    {
        var start = (char)('a' + (seed % 0x1A));
        var family = $"{start}FamilyName";
        var parsed = ParsedFontName.Parse($"{family}{suffix},ExtraBoldItalic");
        return parsed.Weight == ParsedFontName.ExtraBoldWeight && parsed.Italic && parsed.Family == family + suffix
            && ParsedFontName.ToWords(parsed.Family) == $"{start} Family Name" && ParsedFontName.ToWords("MT") == "MT";
    });
}
