// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which code points a PDF/A text-showing operator actually uses.</summary>
public sealed class PdfATextShowFuzzTests
{
    /// <summary>Type 3 character procedures use their own resource dictionary when declared, otherwise the font's.</summary>
    [Test]
    public void CharacterProcedureResourcesOverrideTheFont() =>
        Gen.Bool.Sample(static own =>
        {
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                "/Contents 4 0 R /Resources << /Font << /T 5 0 R >> >>",
                MiniPdf.Stream(string.Empty, "/T 1 Tf (A) Tj"),
                "<< /Subtype /Type3 /CharProcs << /A 6 0 R >> /Resources << /F false >> >>",
                MiniPdf.Stream(own ? "/Resources << /F true >>" : string.Empty, "q Q"));
            using var budget = FuzzInputs.Budget();
            var state = PdfATextWalk.Run(new(doc, PdfALevel.PdfA2B, budget.Token));
            var resources = state.GetDistinctResources();
            return resources.Count == 1 + 1 && resources.Any(item => item.Get(KnownName.F).Kind == PdfKind.Boolean && item.Get(KnownName.F).AsBoolean() == own);
        });

    /// <summary>Only strings in a TJ array select glyphs. Rendering mode and replacement text are independent flags on each selected code.</summary>
    [Test]
    public void ArrayTextUsesCodesNotKerningNumbers() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.OneOf(PdfAFontKind.Type1, PdfAFontKind.Type0, PdfAFontKind.Type3)).Sample(static (longString, invisible, replacement, kind) =>
        {
            const int overStack = 257;
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var state = new PdfATextWalkState(new(doc, PdfALevel.PdfA2B, budget.Token));
            var font = new PdfAFontUse(doc.Catalog, kind, null);
            var frame = new PdfATextFrame(null, new(font, invisible ? PdfATextWalk.InvisibleMode : 0), -1);
            frame.Marked.Push(new(replacement, -1));
            var bytes = Encoding.ASCII.GetBytes($"[({new string('A', longString ? overStack : 1)}) 55 <42>] TJ 1 1 (ignored) \"");
            Span<ContentOperand> operands = stackalloc ContentOperand[FuzzInputs.MaximumTokens];
            var reader = new ContentReader(bytes, doc.Objects.Names, operands);
            while (reader.Next(out var op))
            {
                if (!PdfATextShow.Apply(state, frame, ref reader, op))
                {
                    return false;
                }
            }

            var flags = (invisible ? PdfAGlyphUse.Invisible : PdfAGlyphUse.Rendered) | (replacement ? PdfAGlyphUse.None : PdfAGlyphUse.WithoutActualText);
            return state.Used is [var used] && ReferenceEquals(used, font) && (kind == PdfAFontKind.Type0
                ? font.Glyphs.Count == 0
                : font.Glyphs.Count == 1 + 1 && font.Glyphs.GetValueOrDefault('A') == flags && font.Glyphs.GetValueOrDefault('B') == flags);
        });
}
