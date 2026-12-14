// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the glyph widths and bytes that field appearances actually use.</summary>
public sealed class FormFontFuzzTests
{
    /// <summary>The width of three missing glyphs at one unit each.</summary>
    private const int MissingAdvance = 3;

    /// <summary>An absent Unicode character uses a question mark if mapped, or a zero code of the font's unit width.</summary>
    [Test]
    public void MissingCharacterUsesTheAvailableReplacement() =>
        Gen.Bool.Sample(static hasQuestion =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var dictionary = new PdfDictionary(doc.Objects);
            var cache = new PdfFontCache(font => new FormCodeMapFuzzTests.MixedFont(font, hasQuestion));
            var request = new FormFontRequest(doc.Objects, doc.Objects.Names.Intern("Test"u8), PdfValue.FromDictionary(dictionary), cache);
            var font = FormFont.Make(request, dictionary)!;
            using var codes = font.Encode("😀", budget.Token);
            return codes.Length == 1 && codes.Slice(0, 1).SequenceEqual(hasQuestion ? "?"u8 : "\0"u8);
        });

    /// <summary>Incomplete descriptors use standard height and advance unless a positive missing width overrides it.</summary>
    [Test]
    public void MissingFontMetricsFallBackIndependently() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (descriptorPresent, emptyBox, missingWidth) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var store = doc.Objects;
            var dictionary = new PdfDictionary(store);
            dictionary.Set(KnownName.Widths, PdfValue.FromArray(PdfArray.FromNumbers(store, [1])));
            if (descriptorPresent)
            {
                var descriptor = new PdfDictionary(store);
                dictionary.Set(KnownName.FontDescriptor, PdfValue.FromDictionary(descriptor));
                if (emptyBox)
                {
                    descriptor.Set(KnownName.FontBBox, PdfValue.FromArray(PdfArray.FromNumbers(store, [0, 0, 1, 0])));
                }

                descriptor.Set(KnownName.MissingWidth, PdfValue.FromInteger(missingWidth ? 1 : 0));
            }

            var font = FormFont.Make(new(store, store.Names.Intern("Test"u8), PdfValue.FromDictionary(dictionary), null), dictionary)!;
            var standard = FormFont.CreateFallback(store);
            using var encoded = font.Encode("A", CancellationToken.None);
            using var fallback = standard.Encode("A", CancellationToken.None);
            var expected = descriptorPresent && missingWidth ? 1 : fallback.GetWidth(0);
            return encoded.GetWidth(0) - expected is 0 && font.Ascent - standard.Ascent is 0 && font.Descent - standard.Descent is 0 && font.LineHeight - standard.LineHeight is 0;
        });

    /// <summary>Cancellation after preparing the character map leaves the next encoding independent.</summary>
    [Test]
    public void CancelledEncodingReturnsItsStorage() =>
        Gen.Byte.Sample(static extra =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var font = FormFont.CreateFallback(doc.Objects);
            var text = new string('A', extra + 1);
            var cancelled = new CancellationToken(true);
            _ = Assert.Throws<OperationCanceledException>(() => font.EncodePrepared(text, 1, cancelled));
            using var next = font.Encode(text, budget.Token);
            return next.Length == text.Length && next.Slice(0, next.Length).IndexOfAnyExcept((byte)'A') == -1;
        });

    /// <summary>Simple fonts use their explicit widths and use MissingWidth for unlisted codes.</summary>
    [Test]
    public void ExplicitWidthsAndDescriptorOverrideTheBaseFont() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (width, negative, fieldResources) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var store = doc.Objects;
            var font = new PdfDictionary(store);
            var descriptor = new PdfDictionary(store);
            descriptor.Set(KnownName.Ascent, PdfValue.FromInteger(width + 1));
            descriptor.Set(KnownName.Descent, PdfValue.FromInteger(negative ? -width : width));
            descriptor.Set(KnownName.MissingWidth, PdfValue.FromInteger(1));
            descriptor.Set(KnownName.FontBBox, PdfValue.FromArray(PdfArray.FromNumbers(store, [0, -1, 1, width + 1])));
            font.Set(KnownName.FontDescriptor, PdfValue.FromDictionary(descriptor));
            font.Set(KnownName.FirstChar, PdfValue.FromInteger('A'));
            font.Set(KnownName.Widths, PdfValue.FromArray(PdfArray.FromNumbers(store, [width])));
            var table = new PdfDictionary(store);
            table.Set(store.Names.Intern("Test"u8), PdfValue.FromDictionary(font));
            var resources = new PdfDictionary(store);
            resources.Set(KnownName.Font, PdfValue.FromDictionary(table));
            var widget = new PdfDictionary(store);
            if (fieldResources)
            {
                widget.Set(KnownName.DR, PdfValue.FromDictionary(resources));
            }

            var found = FormFont.Find(store, "Test"u8, widget, null, resources, null);
            using var codes = found.Encode("A\r\nB😀\t", budget.Token);
            return found.Ascent - (width + 1) is 0 && found.Descent + width is 0 && found.LineHeight - (width + 1 + 1) is 0
                && codes.Measure(0, 1) - width is 0 && codes.GetKind(1) == FormCodes.LineFeed
                && codes.Measure(1, codes.Length - 1) - MissingAdvance is 0 && codes.Slice(0, codes.Length).SequenceEqual("A\nB? "u8);
        });

    /// <summary>A composite font's reverse map uses its original two-byte code. Without a font reader it falls back instead.</summary>
    [Test]
    public void CompositeEncodingRetainsBothBytes() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (vertical, extra) =>
        {
            const string map = "begincmap 1 begincodespacerange <0000> <FFFF> endcodespacerange 1 beginbfchar <0022> <0041> endbfchar endcmap";
            using var fixture = new FontTestDocument(new() { Subtype = "Type0", CidEncoding = vertical ? "/Identity-V" : "/Identity-H", Program = TestFont.Create(), ToUnicode = map });
            using var budget = FuzzInputs.Budget();
            var doc = fixture.Document;
            var page = PdfDocumentPages.GetPage(doc, 0);
            var widget = new PdfDictionary(doc.Objects);
            var cache = new PdfFontCache(_ => fixture.Font);
            var font = FormFont.Find(doc.Objects, "F1"u8, widget, null, page.Resources, cache);
            var uncached = FormFont.Find(doc.Objects, "F1"u8, widget, null, page.Resources, null);
            using var codes = font.Encode(new string('A', 1 + extra), budget.Token);
            return uncached.IsFallback && !font.IsFallback && codes.Length == 1 + extra && codes.Slice(extra, 1).SequenceEqual("\0\""u8)
                && font.Ascent >= 0 && font.Descent <= 0 && font.LineHeight - (font.Ascent - font.Descent) is 0;
        });

    /// <summary>Built-in and fallback fonts have independent names and reuse their resource dictionary on repeated requests.</summary>
    [Test]
    public void StandardFontsExposeTheirOwnResources() =>
        FuzzShapes.Cycle(static shape => Gen.Const(shape.Pick(Enum.GetValues<StandardFont>()))).Sample(
            static standard =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                var fallback = FormFont.CreateFallback(doc.Objects);
                var font = FormFont.CreateStandard(doc.Objects, standard, "Text");
                var resources = font.GetResources(doc.Objects);
                return !font.IsFallback && fallback.IsFallback && font.Name != fallback.Name && ReferenceEquals(resources, font.GetResources(doc.Objects))
                    && resources.GetDictionary(KnownName.Font)!.Get(font.Key).Equals(font.Resource);
            },
            iter: FuzzInputs.CombinedCases);
}
