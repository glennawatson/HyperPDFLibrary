// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares subset outlines and advances to the same glyphs in the source CFF.</summary>
public sealed class CffSubsetterFuzzTests
{
    /// <summary>A subset without local subroutines retains duplicate glyph names; the lowest glyph wins lookup.</summary>
    [Test]
    public void DuplicateNamesKeepTheLowestGlyph() => Gen.Byte.Sample(static seed =>
    {
        var raw = EmbeddedCffFontTests.CffOf(TestCffFont.Create(new()));
        if (!CffFaceReader.TryRead(raw, out var original))
        {
            return false;
        }

        var matrix = new List<byte>();
        CffWriting.Entry(matrix, 0x0C07, -1 - seed, 0, 0, 1, 0, 0);
        var face = original with { FontMatrix = [.. matrix], Dicts = [new([], [], default)], Charset = [.. original.Charset] };
        face.Charset[sizeof(ushort)] = face.Charset[1];
        var bytes = CffSubsetWriter.Write(face, [0, 1, sizeof(ushort)], new bool[face.GlyphCount], new(face), false, false, "NamedSubset");
        if (!CffProgram.TryParse(bytes, out var result))
        {
            return false;
        }

        var name = result.GetGlyphName(1);
        return !name.IsEmpty && name.SequenceEqual(result.GetGlyphName(sizeof(ushort))) && result.GetGlyphByName(name) == 1
            && FuzzInputs.Near(result.UnitsPerEm, TestFont.UnitsPerEm);
    });

    /// <summary>Both CID and name-keyed fonts keep their subroutine and accent dependencies, but ignore invalid and duplicate glyphs.</summary>
    [Test]
    public void RenumberedAndStableGlyphsRetainOutlines() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (seed, cid, accents) =>
    {
        var cff = EmbeddedCffFontTests.CffOf(TestCffFont.Create(new() { CidKeyed = cid, Accents = accents }));
        var selected = TestFont.GlyphOf(TestFont.Characters[seed % TestFont.Characters.Length]);
        int[] shown = [selected, TestFont.EAcuteGlyph, selected, 0, -1, int.MaxValue];
        const string name = "ABCDEF+Selected";
        var numbered = CffSubsetter.Renumber(cff, shown, name);
        var stable = CffSubsetter.KeepNumbers(cff, shown, name);
        if (numbered is null || stable is null || !CffProgram.TryParse(cff, out var before) || !CffProgram.TryParse(numbered.Data, out var after)
            || !CffProgram.TryParse(stable, out var kept) || numbered.Original.Length != after.GlyphCount || kept.GlyphCount != before.GlyphCount
            || numbered.Original[0] != 0 || numbered.Original[1] != selected || numbered.Original.Distinct().Count() != numbered.Original.Length)
        {
            return false;
        }

        for (var i = 0; i < after.GlyphCount; i++)
        {
            var original = numbered.Original[i];
            var expected = OutlineRecorder.Record(before, original);
            if (OutlineRecorder.Record(after, i) != expected || OutlineRecorder.Record(kept, original) != expected || !FuzzInputs.Near(before.GetAdvanceWidth(original), after.GetAdvanceWidth(i)))
            {
                return false;
            }
        }

        var unused = selected == TestFont.GlyphOf('A') ? TestFont.GlyphOf('B') : TestFont.GlyphOf('A');
        return OutlineRecorder.Record(kept, unused).Length == 0 && CffSubsetter.Renumber(new byte[] { seed }, shown, name) is null
            && CffSubsetter.KeepNumbers(new byte[] { seed }, shown, name) is null;
    });
}
