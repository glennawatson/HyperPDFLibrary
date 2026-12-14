// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Fonts.Embedding;
using HyperPdfLibrary.Tests.Graphics;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the glyphs shown in an embedded font against its finished program and encoding.</summary>
public sealed class PdfEmbeddedFontFuzzTests
{
    /// <summary>Two characters using one glyph require one replacement text span across the whole run.</summary>
    [Test]
    public void AmbiguousGlyphMarksWholeRun() => Gen.Byte.Sample(static seed =>
    {
        var source = PdfFontSource.OpenOrThrow(TestFont.Create());
        var glyph = source.GetGlyph('A');
        var text = $"A{(char)('a' + (seed % 0x1A))}";
        var font = PdfEmbeddedFont.Create(new PdfDocumentBuilder(), source, PdfEmbeddedFontOptions.Default with { ActualText = PdfActualTextPolicy.WholeRun });
        var content = default(PdfContentBuilder);
        try
        {
            PdfShapedGlyph[] run = [new(glyph, 0, 1, 0, 0), new(glyph, 1, 1, 0, 0)];
            font.ShowGlyphs(ref content, text, run, 1);
            var stream = Encoding.ASCII.GetString(content.ToArray());
            var start = stream.IndexOf("/ActualText", StringComparison.Ordinal);
            font.Finish();
            font.Finish();
            return font.IsFinished && start >= 0 && start == stream.LastIndexOf("/ActualText", StringComparison.Ordinal)
                && stream.Contains("EMC", StringComparison.Ordinal);
        }
        finally
        {
            content.Dispose();
        }
    });

    /// <summary>Whole and subset fonts keep the source mapping and correct writing mode, whether shaped by the basic or OpenType shaper.</summary>
    [Test]
    public void FontResourceReflectsShownGlyphs() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (seed, compact, vertical, whole) =>
    {
        var flags = whole ? 0x0100 : 0;
        var data = compact ? TestCffFont.Create(new() { EmbeddingFlags = flags, Vertical = vertical, CidKeyed = (seed & 1) != 0 }) : TestFont.Create(flags, null, false, vertical);
        var source = PdfFontSource.OpenOrThrow(data);
        var options = PdfEmbeddedFontOptions.Default with
        {
            ActualText = (PdfActualTextPolicy)(seed % sizeof(uint)),
            WritingMode = vertical ? PdfWritingMode.Vertical : PdfWritingMode.Horizontal,
            Shaper = whole ? new PdfBasicShaper(source) : null,
            Features = [PdfFontFeature.On("kern"), PdfFontFeature.Off("liga")],
            WriteCidSet = (seed & 1) != 0,
        };
        var document = new PdfDocumentBuilder();
        var font = PdfEmbeddedFont.Create(document, source, options);
        var letter = (char)('A' + (seed % 0x1A));
        var text = $"{letter} Wié";
        List<PdfShapedGlyph> glyphs = [];
        if (font.IsFinished || !ReferenceEquals(font.Source, source) || font.Shape(text, glyphs) || glyphs.Count != text.Length
            || !font.HasGlyph(letter) || !font.HasGlyph(new Rune(letter)) || font.Resource.AsReference() != font.Id
            || !FuzzInputs.Near(font.Measure(text, 1), glyphs.Sum(static g => g.Advance)))
        {
            return false;
        }

        var run = glyphs.ToArray();
        font.Register(text, run);
        var content = default(PdfContentBuilder);
        try
        {
            content.BeginText();
            content.SetFont("F1"u8, 1);
            font.ShowGlyphs(ref content, text, run, 1);
            font.ShowText(ref content, text, 1, 1);
            font.ShowText(ref content, text, 1);
            content.EndText();
            var pdf = EmbeddedFontPdf.Finish(document, font, content.ToArray());
            using var inspector = new EmbeddedFontInspector(pdf);
            var program = compact ? inspector.CompactProgram : inspector.TrueTypeProgram;
            return font.IsFinished && font.GetCode(run[0].Glyph) > 0 && program.Length > 0 && inspector.ToUnicode.Contains("beginbfchar", StringComparison.Ordinal)
                && inspector.Type0.IsName(KnownName.Encoding, vertical ? KnownName.IdentityV : KnownName.IdentityH) && inspector.BaseFont.Contains('+') != whole;
        }
        finally
        {
            content.Dispose();
        }
    });

    /// <summary>Store and generic sink overloads finish only their own fonts, and repeated calls leave existing codes usable.</summary>
    [Test]
    public void FinishAllPreservesCodes() => Gen.Byte.Sample(static seed =>
    {
        using var store = FixTestHelpers.Store();
        var builder = new PdfDocumentBuilder();
        var source = PdfFontSource.OpenOrThrow(TestFont.Create());
        PdfEmbeddedFont.FinishAll(store);
        PdfEmbeddedFont.FinishAll(builder);
        var first = PdfEmbeddedFont.Create(store, source);
        var next = PdfEmbeddedFont.Create(store, source, PdfEmbeddedFontOptions.Default);
        var third = PdfEmbeddedFont.Create(builder, source);
        var glyph = source.GetGlyph(TestFont.Characters[seed % TestFont.Characters.Length]);
        var code = first.GetCode(glyph);
        PdfEmbeddedFont.FinishAll(store);
        PdfEmbeddedFont.FinishAll(store);
        if (!first.IsFinished || !next.IsFinished || third.IsFinished || first.GetCode(glyph) != code)
        {
            return false;
        }

        PdfEmbeddedFont.FinishAll(builder);
        try
        {
            _ = first.GetCode(glyph == 1 ? glyph + 1 : 1);
            return false;
        }
        catch (InvalidOperationException)
        {
            return third.IsFinished;
        }
    });
}
