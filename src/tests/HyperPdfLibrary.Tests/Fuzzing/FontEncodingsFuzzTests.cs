// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Data;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the forward and reverse encodings of single-byte PDF font codes.</summary>
public sealed class FontEncodingsFuzzTests
{
    /// <summary>Reverse lookup returns the first code with the same spelling, including for duplicate glyph names.</summary>
    [Test]
    public void NamesMapBackToTheirFirstCode() => Gen.Byte.Sample(static code =>
    {
        foreach (var encoding in Enum.GetValues<FontEncoding>())
        {
            var name = FontEncodings.GetGlyphName(encoding, code);
            var first = FontEncodings.GetCode(encoding, name);
            if (name.IsEmpty)
            {
                if (first != -1)
                {
                    return false;
                }
            }
            else if (first < 0 || first > code || !FontEncodings.GetGlyphName(encoding, first).SequenceEqual(name))
            {
                return false;
            }
        }

        return FontEncodings.GetGlyphName(FontEncoding.Standard, -1).IsEmpty && FontEncodings.GetCode(FontEncoding.None, "A"u8) == -1;
    });
}
