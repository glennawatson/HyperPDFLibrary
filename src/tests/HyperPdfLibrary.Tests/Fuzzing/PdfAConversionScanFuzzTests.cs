// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the conversion inventory across pages, patterns, forms and Type 3 procedures.</summary>
public sealed class PdfAConversionScanFuzzTests
{
    /// <summary>An image codec does not yield executable content. Ordinary path operators change neither save depth nor colour usage.</summary>
    [Test]
    public void EncodedImageDataIsNotAContentProgram() =>
        Gen.Select(Gen.Bool, Gen.OneOf("b", "B", "b*", "B*", "/Span BMC EMC", "1 0 0 1 0 0 cm")).Sample(static (encoded, op) =>
        {
            using var doc = StructureDocuments.OpenPage(string.Empty, "/Contents 4 0 R", MiniPdf.Stream(encoded ? "/Filter /DCTDecode" : string.Empty, op));
            using var budget = FuzzInputs.Budget();
            var facts = PdfAConversionScan.Scan(new(doc, PdfALevel.PdfA2B, [], budget.Token));
            return facts.UnreadableStreams == (encoded ? 1 : 0) && facts.MaxSaveDepth == 0 && facts.UndefinedOperators == 0;
        });

    /// <summary>Inline image dictionaries and disconnected content streams are scanned even in a large resource graph.</summary>
    [Test]
    public void InlineImageFlagsAreSeparateFromUnreadableStreams() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (interpolate, forbidden, value) =>
        {
            var content = $"BI /W 1 /H 1 /BPC 8 /CS /RGB /I {(interpolate ? "true" : "false")} {(forbidden ? "/F /LZW" : string.Empty)} ID abc EI q Q";
            using var doc = StructureDocuments.OpenPage(string.Empty, "/Contents [4 0 R 5 0 R]", MiniPdf.Stream(string.Empty, content), "null");
            var extras = new PdfArray(doc.Objects);
            for (var i = 0; i < byte.MaxValue; i++)
            {
                extras.Add(PdfValue.FromReference(StoreEditing.Add(doc.Objects, PdfValue.FromInteger(i))));
            }

            doc.Catalog.Set(KnownName.K, PdfValue.FromArray(extras));
            const int unreadableObject = 5;
            StoreEditing.Replace(doc.Objects, new(unreadableObject, 0), PdfValue.FromStream(PdfAFontStreamsFuzzTests.ClosedStream(value)));
            using var budget = FuzzInputs.Budget();
            var facts = PdfAConversionScan.Scan(new(doc, PdfALevel.PdfA2B, [], budget.Token));
            return facts.InlineInterpolated == (interpolate ? 1 : 0) && facts.InlineForbiddenFilters == (forbidden ? 1 : 0) && facts.UnreadableStreams == 1 && facts.UsesRgb;
        });

    /// <summary>Repeated restores cannot drive save depth negative. A pattern and a font procedure contribute even if the page never paints them.</summary>
    [Test]
    public void SeparateStreamsContributeToOneInventory() =>
        Gen.Select(Gen.Int[0, FuzzInputs.MaximumTokens], Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (saves, array, unreadable, defaults) =>
        {
            var page = array ? "[4 0 R false 4 0 R]" : "4 0 R";
            var space = defaults ? "/ColorSpace << /DefaultRGB /DeviceRGB >>" : string.Empty;
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                $"/Contents {page} /Resources << {space} /Pattern << /T 5 0 R >> /Font << /F 6 0 R >> >>",
                MiniPdf.Stream(string.Empty, $"Q Q {string.Concat(Enumerable.Repeat("q ", saves))} /DeviceRGB cs 1 1 1 rg pageUnknown"),
                MiniPdf.Stream("/PatternType 1", "/Perceptual ri 1 0 0 0 K"),
                "<< /Subtype /Type3 /CharProcs << /A 7 0 R /B false >> >>",
                MiniPdf.Stream(unreadable ? "/Filter /FlateDecode" : string.Empty, "/Private ri 1 G"));
            using var budget = FuzzInputs.Budget();
            var facts = PdfAConversionScan.Scan(new(doc, PdfALevel.PdfA2B, [], budget.Token));
            return facts.MaxSaveDepth == saves && facts.UndefinedOperators == (array ? 1 + 1 : 1) && facts.UsesRgb != defaults && facts.UsesCmyk
                && facts.UsesGray != unreadable && facts.UnknownIntents == (unreadable ? 0 : 1) && facts.UnreadableStreams == (unreadable ? 1 : 0);
        });
}
