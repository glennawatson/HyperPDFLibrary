// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using HyperPdfLibrary.Drawing;

namespace HyperPdfLibrary.Fonts.Programs;

/// <summary>
/// A font face drawn from a font program the library has parsed, such as a font file an application found on the system or
/// bundled itself. It gives the library the glyphs, advances and outlines of the program, so text can be laid out and drawn
/// with it without a native font backend.
/// </summary>
[DebuggerDisplay("FontProgramFace: {FamilyName}")]
public sealed class FontProgramFace : IPdfFontFace
{
    /// <summary>The glyphs of the program, in thousandths of an em.</summary>
    private readonly ProgramGlyphSource _glyphs;

    /// <summary>Initializes a new instance of the <see cref="FontProgramFace"/> class.</summary>
    /// <param name="familyName">The family name the face is known by.</param>
    /// <param name="weight">The face's weight, from 100 to 900.</param>
    /// <param name="italic">Whether the face is italic or oblique.</param>
    /// <param name="program">The parsed font program.</param>
    /// <exception cref="ArgumentNullException"><paramref name="familyName"/> or <paramref name="program"/> is <see langword="null"/>.</exception>
    public FontProgramFace(string familyName, int weight, bool italic, FontProgram program)
    {
        ArgumentNullException.ThrowIfNull(familyName);
        ArgumentNullException.ThrowIfNull(program);
        FamilyName = familyName;
        Weight = weight;
        Italic = italic;
        _glyphs = new(program);
    }

    /// <inheritdoc/>
    public string FamilyName { get; }

    /// <inheritdoc/>
    public int Weight { get; }

    /// <inheritdoc/>
    public bool Italic { get; }

    /// <inheritdoc/>
    public int GlyphCount => _glyphs.GlyphCount;

    /// <inheritdoc/>
    public float Ascent => _glyphs.Ascent;

    /// <inheritdoc/>
    public float Descent => _glyphs.Descent;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetGlyph(int unicode) => unicode <= 0 ? 0 : Math.Max(_glyphs.Program.GetGlyphByUnicode(unicode), 0);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float GetAdvance(int glyph) => (uint)glyph < (uint)GlyphCount ? _glyphs.GetAdvance(glyph) : 0;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PdfPath? BuildOutline(int glyph) => (uint)glyph < (uint)GlyphCount ? _glyphs.BuildOutline(glyph, Matrix3x2.Identity) : null;

    /// <inheritdoc/>
    public void Dispose()
    {
        // The parsed program is shared by every face made from the same file, and the collector frees it.
    }
}
