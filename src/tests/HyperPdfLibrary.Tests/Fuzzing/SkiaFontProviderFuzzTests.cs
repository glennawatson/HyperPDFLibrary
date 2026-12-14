// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Render.Skia.Fonts;
using SkiaSharp;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks system font lookup without requiring a particular family to be installed.</summary>
public sealed class SkiaFontProviderFuzzTests
{
    /// <summary>The lightest weight accepted for family matching.</summary>
    private const int Lightest = 100;

    /// <summary>The heaviest weight accepted for family matching.</summary>
    private const int Heaviest = 900;

    /// <summary>The last Unicode scalar.</summary>
    private const int LastScalar = 0x10FFFF;

    /// <summary>Missing and empty native results cannot supply a face, whatever style was requested.</summary>
    [Test]
    public void EmptyMatchesAreRejected() => Gen.Select(Gen.Int[Lightest, Heaviest], Gen.Bool).Sample(static (weight, italic) =>
        SkiaFontProvider.FromMatch(null, weight, italic) is null && SkiaFontProvider.FromMatch(SKTypeface.Empty, weight, italic) is null);

    /// <summary>Matching the shared fallback family yields an owned, usable face if that family is installed.</summary>
    [Test]
    public void FamilyMatchesHaveGlyphs()
    {
        var provider = new SkiaFontProvider();
        using var shared = provider.DefaultFace;
        Gen.Select(Gen.Int[Lightest, Heaviest], Gen.Bool, Gen.Bool).Sample(
            (weight, italic, known) =>
            {
                var name = known ? shared.FamilyName : "HyperPDF missing family";
                using var face = provider.Match(name, weight, italic);
                return ReferenceEquals(provider.DefaultFace, shared)
                    && (face is null ? !known || shared.GlyphCount == 0 : face.GlyphCount > 0 && !string.IsNullOrEmpty(face.FamilyName));
            },
            threads: 1);
    }

    /// <summary>Any returned fallback for a scalar has a glyph for that scalar.</summary>
    [Test]
    public void CharacterMatchesContainTheRequestedGlyph()
    {
        var provider = new SkiaFontProvider();
        Gen.OneOf(Gen.Int['A', 'Z'], Gen.Int[1, LastScalar]).Sample(
            scalar =>
            {
                using var face = provider.MatchCharacter(scalar);
                return face is null || (!string.IsNullOrEmpty(face.FamilyName) && face.GetGlyph(scalar) > 0);
            },
            threads: 1);
    }
}
