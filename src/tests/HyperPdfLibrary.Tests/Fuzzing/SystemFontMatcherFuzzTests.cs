// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Data;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks face selection and ownership without relying on fonts installed on the host.</summary>
public sealed class SystemFontMatcherFuzzTests
{
    /// <summary>A reentrant provider can publish the requested face before the outer match completes; only the winning face is kept.</summary>
    [Test]
    public void NestedProviderMatchOwnsOnlyOneFace() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, usable) =>
    {
        const string family = "Noto Sans CJK JP";
        var request = new SubstituteRequest(family, StandardFont.None, FontFlags.None, seed + 1, CjkScript.Japanese);
        SystemFontMatcher? matcher = null;
        SubstituteFace? winner = null;
        var losing = new Face(family) { GlyphCount = usable ? 1 : 0 };
        var entering = true;
        var provider = new Provider { Select = Select };
        matcher = new(provider, new());
        var matched = matcher.Match(request);
        return matched.FamilyName == family && ReferenceEquals(winner, matched) && losing.Disposed;

        Face Select(string name, int weight, bool italic)
        {
            if (!entering)
            {
                return new(name, weight, italic);
            }

            entering = false;
            winner = matcher!.Match(request);
            return losing;
        }
    });

    /// <summary>Embedded standard faces take priority; with a damaged bundle the same styles reach the platform provider.</summary>
    [Test]
    public void StandardFamiliesAndStyles() => Gen.Byte.Sample(static seed =>
    {
        var damaged = DamagedResources(seed);
        var provider = new Provider { Select = static (family, weight, italic) => new Face(family, weight, italic) };
        var matcher = new SystemFontMatcher(provider, damaged);
        foreach (var standard in Enum.GetValues<StandardFont>())
        {
            if (standard == StandardFont.None)
            {
                continue;
            }

            var family = standard switch
            {
                StandardFont.Symbol => "Standard Symbols PS",
                StandardFont.ZapfDingbats => "D050000L",
                >= StandardFont.Courier and <= StandardFont.CourierOblique => "Courier New",
                >= StandardFont.TimesRoman and <= StandardFont.TimesItalic => "Times New Roman",
                _ => "Helvetica",
            };
            var italic = standard.ToString().EndsWith("Italic", StringComparison.Ordinal) || standard.ToString().EndsWith("Oblique", StringComparison.Ordinal);
            var weight = standard.ToString().Contains("Bold", StringComparison.Ordinal) ? ParsedFontName.BoldWeight : ParsedFontName.NormalWeight;
            var request = new SubstituteRequest(string.Empty, standard, FontFlags.None, seed, CjkScript.None);
            var result = matcher.Match(request);
            if (result.IsRequestedFamily || result.FamilyName != family || provider.Last is not { } face || face.Weight != weight || face.Italic != italic
                || !ReferenceEquals(result, matcher.Match(request)))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Family matching ignores case and spaces, but not an added, missing or different letter.</summary>
    [Test]
    public void RequestedFamilyAndWeight() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, forced) =>
    {
        var weight = seed + 1;
        var flags = forced ? FontFlags.Italic | FontFlags.ForceBold : FontFlags.None;
        foreach (var actual in new[] { "  pencil  FACE ", "PencilFaceX", "PencilFac", "PencilCase" })
        {
            var provider = new Provider { Select = (family, w, italic) => family == "Pencil Face" ? new Face(actual, w, italic) : null };
            var matcher = new SystemFontMatcher(provider, new());
            var request = new SubstituteRequest("PencilFace", StandardFont.None, flags, weight, CjkScript.None);
            var face = matcher.Match(request);
            if (face.IsRequestedFamily != (actual.TrimStart().StartsWith("pencil", StringComparison.Ordinal)) || face.FamilyName != actual
                || provider.Last?.Weight != (forced ? ParsedFontName.BoldWeight : weight) || provider.Last.Italic != forced)
            {
                return false;
            }

            var named = matcher.Match(request with { BaseFont = "PencilFace-BoldItalic" });
            if (named.FamilyName != actual || provider.Last.Weight != ParsedFontName.BoldWeight || !provider.Last.Italic)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Script-specific families win over generic substitutes. Cached misses can be replaced by a later character match.</summary>
    [Test]
    public void ScriptAndCharacterFallback() => Gen.Byte.Sample(static seed =>
    {
        foreach (var script in Enum.GetValues<CjkScript>())
        {
            var family = script switch
            {
                CjkScript.Japanese => "Noto Sans CJK JP",
                CjkScript.TraditionalChinese => "Noto Sans CJK TC",
                CjkScript.SimplifiedChinese => "Noto Sans CJK SC",
                CjkScript.Korean => "Noto Sans CJK KR",
                _ => "Helvetica",
            };
            var provider = new Provider();
            var matcher = new SystemFontMatcher(provider, DamagedResources(seed));
            var request = new SubstituteRequest(string.Empty, StandardFont.None, FontFlags.None, 0, script);
            var fallback = matcher.Match(request);
            if (fallback.FamilyName != "Default" || !ReferenceEquals(fallback, matcher.Match(request)))
            {
                return false;
            }

            foreach (var unusable in new Face?[] { null, new(string.Empty), new(family) { GlyphCount = 0 } })
            {
                provider.Character = unusable;
                if (matcher.MatchCharacter(seed) is not null || unusable is { Disposed: false })
                {
                    return false;
                }
            }

            provider.Character = new(family);
            var first = matcher.MatchCharacter(seed);
            provider.Character = new(family);
            if (first?.FamilyName != family || !ReferenceEquals(first, matcher.MatchCharacter(seed)) || !provider.Character.Disposed
                || !ReferenceEquals(matcher.Match(request), first))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Without embedded programs or a provider no fallback is possible. A valid bundled default still works without a provider.</summary>
    [Test]
    public void NoDefaultFace() => Gen.Byte.Sample(
        static seed =>
    {
        var matcher = new SystemFontMatcher(null, DamagedResources(seed));
        var request = new SubstituteRequest("Absent", StandardFont.None, FontFlags.FixedPitch, 0, CjkScript.None);
        if (matcher.MatchCharacter(seed) is not null)
        {
            return false;
        }

        try
        {
            _ = matcher.Match(request);
            return false;
        }
        catch (InvalidOperationException)
        {
            var partial = DamagedResources(seed);
            partial.Faces.Decoded[BundledFaces.SlotOf(BundledFamily.Sans, false, false)] = null;
            var fallback = new SystemFontMatcher(null, partial);
            var result = fallback.Match(request with { Flags = FontFlags.Serif });
            return result.IsBundled && result.FamilyName == "Arimo-Regular" && ReferenceEquals(result, fallback.CreateFallback());
        }
    },
        iter: sizeof(uint));

    /// <summary>Builds an independent set of unreadable font programs to exercise platform fallback.</summary>
    /// <param name="seed">The byte of each damaged program.</param>
    /// <returns>The font resources.</returns>
    private static PdfFontResources DamagedResources(byte seed)
    {
        var resources = new PdfFontResources();
        Array.Fill(resources.Faces.Decoded, new byte[] { seed });
        return resources;
    }

    /// <summary>A provider with a configurable family search and character result.</summary>
    internal sealed class Provider : IPdfFontProvider
    {
        /// <inheritdoc/>
        public IPdfFontFace DefaultFace => new Face("Default");

        /// <summary>Gets the family selector.</summary>
        internal Func<string, int, bool, Face?> Select { get; init; } = static (_, _, _) => null;

        /// <summary>Gets the most recent matching face.</summary>
        internal Face? Last { get; private set; }

        /// <summary>Gets or sets the next character match.</summary>
        internal Face? Character { get; set; }

        /// <inheritdoc/>
        public IPdfFontFace? Match(string family, int weight, bool italic) => Last = Select(family, weight, italic);

        /// <inheritdoc/>
        public IPdfFontFace? MatchCharacter(int unicode) => Character;
    }

    /// <summary>A platform face recording the ownership and style selected by the matcher.</summary>
    /// <param name="family">The face family.</param>
    /// <param name="weight">The face weight.</param>
    /// <param name="italic">Whether the face slants.</param>
    internal sealed class Face(string family, int weight = ParsedFontName.NormalWeight, bool italic = false) : IPdfFontFace
    {
        /// <inheritdoc/>
        public string FamilyName => family;

        /// <inheritdoc/>
        public int Weight => weight;

        /// <inheritdoc/>
        public bool Italic => italic;

        /// <inheritdoc/>
        public int GlyphCount { get; init; } = byte.MaxValue + 1;

        /// <inheritdoc/>
        public float Ascent => 1;

        /// <inheritdoc/>
        public float Descent => -1;

        /// <summary>Gets a value indicating whether the matcher released this face.</summary>
        internal bool Disposed { get; private set; }

        /// <summary>Gets the character that this face cannot draw.</summary>
        internal int MissingCharacter { get; init; } = -1;

        /// <inheritdoc/>
        public int GetGlyph(int unicode)
        {
            if (unicode == MissingCharacter)
            {
                return 0;
            }

            return unicode > byte.MaxValue ? 1 : unicode;
        }

        /// <inheritdoc/>
        public float GetAdvance(int glyph) => glyph;

        /// <inheritdoc/>
        public PdfPath? BuildOutline(int glyph)
        {
            if (glyph == 0)
            {
                return null;
            }

            var builder = new PdfPathBuilder();
            builder.AddRect(new(0, 0, glyph, 1));
            return builder.Detach();
        }

        /// <inheritdoc/>
        public void Dispose() => Disposed = true;
    }
}
