// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Programs;

namespace HyperPdfLibrary.Tests.Fonts;

/// <summary>Tests the font face drawn from a parsed font program.</summary>
public sealed class FontProgramFaceTests
{
    /// <summary>The weight the test face is given.</summary>
    private const int Bold = 700;

    /// <summary>A letter every bundled sans face has.</summary>
    private const int LetterA = 'A';

    /// <summary>A private-use code point no bundled face draws.</summary>
    private const int PrivateUse = 0xE000;

    /// <summary>Verifies the face reports the name, weight and style it was given, and the program's glyph count and metrics.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Face_ReportsWhatItWasGiven()
    {
        var program = OpenSans();
        using var face = new FontProgramFace("Test Sans", Bold, true, program);

        await Assert.That(face.FamilyName).IsEqualTo("Test Sans");
        await Assert.That(face.Weight).IsEqualTo(Bold);
        await Assert.That(face.Italic).IsTrue();
        await Assert.That(face.GlyphCount).IsEqualTo(program.GlyphCount);
        await Assert.That(face.Ascent).IsGreaterThan(0);
        await Assert.That(face.Descent).IsLessThan(0);
    }

    /// <summary>Verifies a letter the font has gives a glyph with an advance and an outline.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Letter_HasAGlyphAdvanceAndOutline()
    {
        using var face = new FontProgramFace("Sans", Bold, false, OpenSans());
        var glyph = face.GetGlyph(LetterA);

        await Assert.That(glyph).IsGreaterThan(0);
        await Assert.That(face.GetAdvance(glyph)).IsGreaterThan(0);
        await Assert.That(face.BuildOutline(glyph)).IsNotNull();
    }

    /// <summary>Verifies missing characters and glyphs out of range give the empty results the face interface promises.</summary>
    /// <param name="glyph">A glyph id outside the font.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(int.MaxValue)]
    public async Task OutOfRange_GivesNothing(int glyph)
    {
        using var face = new FontProgramFace("Sans", Bold, false, OpenSans());

        await Assert.That(face.GetGlyph(PrivateUse)).IsEqualTo(0);
        await Assert.That(face.GetGlyph(0)).IsEqualTo(0);
        await Assert.That(face.GetAdvance(glyph)).IsEqualTo(0);
        await Assert.That(face.BuildOutline(glyph)).IsNull();
        await Assert.That(((IPdfFontFace)face).GetTable("GSUB").IsEmpty).IsTrue();
    }

    /// <summary>Verifies the face refuses a missing name or program.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MissingArguments_Throw()
    {
        await Assert.That(static () => new FontProgramFace(null!, Bold, false, OpenSans())).Throws<ArgumentNullException>();
        await Assert.That(static () => new FontProgramFace("Sans", Bold, false, null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Parses the bundled sans font.</summary>
    /// <returns>The program.</returns>
    /// <exception cref="InvalidOperationException">The bundled font does not parse.</exception>
    private static TrueTypeProgram OpenSans() =>
        TrueTypeProgram.TryParse(PdfBundledFonts.GetFontFile(PdfBundledFontFamily.Sans, false, false), out var program)
            ? program
            : throw new InvalidOperationException("The bundled sans font did not parse.");
}
