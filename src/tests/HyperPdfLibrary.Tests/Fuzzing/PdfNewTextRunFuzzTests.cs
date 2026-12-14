// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Fonts.Shaping;
using HyperPdfLibrary.Tests.PageObjects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that each new line is written whole and that only lines using the same font share a resource.</summary>
public sealed class PdfNewTextRunFuzzTests
{
    /// <summary>The size of one pooled chunk of WinAnsi text.</summary>
    private const int Chunk = 4096;

    /// <summary>The number of document round trips per property.</summary>
    private const int Samples = 16;

    /// <summary>A built-in font can write more than one buffer of glyphs as one show. The resource name resolves after saving.</summary>
    [Test]
    public void EntireWinAnsiLineSurvivesSaving() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Enum<AppearanceFont>()).Sample(
            static (extra, longLine, look) =>
            {
                var words = $"{new string('z', extra + (longLine ? Chunk : 0))}£";
                var bytes = PageObjectSamples.Edit(PageObjectSamples.Page(string.Empty), content =>
                {
                    var run = PdfNewTextRun.Create(content, words, look);
                    var builder = default(PdfContentBuilder);
                    try
                    {
                        builder.BeginText();
                        run.SelectFont(ref builder, 1);
                        run.Show(ref builder, 1);
                        builder.EndText();
                        run.Finish();
                        PdfPageContentEditing.Append(content, builder.WrittenSpan);
                    }
                    finally
                    {
                        builder.Dispose();
                    }
                });
                using var doc = PdfDocumentReader.Open(bytes, null);
                var text = (PdfTextObject)PdfPageContentReader.Read(doc, 0).Objects.Single();
                return text.Text == words && text.GlyphCount == words.Length && !text.FontName.IsNone;
            },
            iter: Samples);

    /// <summary>Two lines that need the same embedded program share it; switching to WinAnsi or a different program breaks the share.</summary>
    [Test]
    public void FontSelectionIsScopedToTheRun() =>
        Gen.Select(Gen.Bool, Gen.Enum<AppearanceFont>()).Sample(
            static (space, look) =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                var content = PdfPageContentReader.Read(doc, 0);
                const int privateScalar = 0x10FFFD;
                var fixture = new ShapingFixture();
                _ = fixture.AddMapped('x', privateScalar, ShapingFixture.Advance);
                var fallback = PdfFontSource.OpenOrThrow(fixture.Build());
                var text = char.ConvertFromUtf32(privateScalar);
                var bundled = PdfNewTextRun.Create(content, "Ω", look, fallback, null);
                var next = PdfNewTextRun.Create(content, "Ω", look, fallback, bundled);
                var other = PdfNewTextRun.Create(content, text, look, fallback, next);
                var basic = PdfNewTextRun.Create(content, "a", look, null, other);
                var builder = default(PdfContentBuilder);
                try
                {
                    other.SelectFont(ref builder, 1);
                    other.Show(ref builder, 1, space ? 1 : 0);
                    other.Finish();
                    return bundled.IsEmbedded && other.IsEmbedded && !basic.IsEmbedded && next.Shares(bundled) && !other.Shares(next)
                        && !basic.Shares(next) && !next.Shares(null) && next.FontName == bundled.FontName && other.FontName != next.FontName && other.Text == text
                        && !PdfNewTextRun.NeedsEmbedding("a\n") && !PdfNewTextRun.NeedsFallback(" a", look) && PdfNewTextRun.NeedsFallback(text, look)
                        && PdfNewTextRun.BundledCovers(" \u0001Ω", look) && other.Measure(look, 1, []) > 0 && other.Measure(look, 1, null) > 0 && basic.Measure(look, 1, []) > 0;
                }
                finally
                {
                    builder.Dispose();
                }
            },
            iter: Samples);
}
