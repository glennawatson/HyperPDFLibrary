// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Drawing;
using SkiaSharp;

namespace HyperPdfLibrary.Render.Skia.Fonts;

/// <summary>Resolves system font families and character fallbacks through Skia.</summary>
[DebuggerDisplay("SkiaFontProvider: default loaded {_default.IsValueCreated}")]
public sealed class SkiaFontProvider : IPdfFontProvider
{
    /// <summary>The shared platform default face, created only when a fallback needs it.</summary>
    private readonly Lazy<IPdfFontFace> _default = new(static () => new SkiaFontFace(SKTypeface.Default, 0, false));

    /// <inheritdoc/>
    public IPdfFontFace DefaultFace => _default.Value;

    /// <inheritdoc/>
    public IPdfFontFace? Match(string family, int weight, bool italic)
    {
        ArgumentNullException.ThrowIfNull(family);
        var slant = italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright;
        using var style = new SKFontStyle(weight, (int)SKFontStyleWidth.Normal, slant);
        return FromMatch(SKFontManager.Default.MatchFamily(family, style), weight, italic);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IPdfFontFace? MatchCharacter(int unicode) => FromMatch(SKFontManager.Default.MatchCharacter(unicode), 0, false);

    /// <summary>Takes ownership of a font manager result, dropping unnamed or empty faces.</summary>
    /// <param name="typeface">The native result, or null when nothing matched.</param>
    /// <param name="weight">The requested weight.</param>
    /// <param name="italic">Whether the request needs a slanted face.</param>
    /// <returns>The usable face, or null when no glyphs can be drawn.</returns>
    internal static IPdfFontFace? FromMatch(SKTypeface? typeface, int weight, bool italic)
    {
        if (typeface is null)
        {
            return null;
        }

        if (typeface.GlyphCount == 0 || string.IsNullOrEmpty(typeface.FamilyName))
        {
            typeface.Dispose();
            return null;
        }

        return new SkiaFontFace(typeface, weight, italic);
    }
}
