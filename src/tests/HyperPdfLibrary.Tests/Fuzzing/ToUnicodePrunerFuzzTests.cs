// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Fonts.CMaps;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Redaction;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that pruning a shared Unicode map preserves codes still used by another font.</summary>
public sealed class ToUnicodePrunerFuzzTests
{
    /// <summary>The number of combinations of surviving codes.</summary>
    private const int Samples = 32;

    /// <summary>Live codes survive across distinct fonts and nested forms even if those fonts lost no text.</summary>
    [Test]
    public void SharedMapsKeepCodesUsedByOtherFonts() =>
        Gen.Select(Gen.OneOf('A', 'B', 'C', 'D'), Gen.OneOf('A', 'B', 'C'), Gen.Bool).Sample(
            static (removed, kept, nested) =>
            {
                using var budget = FuzzInputs.Budget();
                var pdf = new RenderTestPdf(1, 1);
                var map = pdf.AddStream(string.Empty, "1 beginbfrange <41> <43> <0058> endbfrange");
                var first = pdf.AddObject($"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /ToUnicode {map} 0 R >>");
                var second = pdf.AddObject($"<< /Type /Font /Subtype /Type1 /BaseFont /Courier /ToUnicode {map} 0 R >>");
                var fonts = $"/Font << /First {first} 0 R /Second {second} 0 R >>";
                var text = $"BT /Second 1 Tf ({kept}) Tj ET";
                var form = pdf.AddStream($"/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << {fonts} >>", text);
                pdf.Resources = $"{fonts} /XObject << /Fm {form} 0 R >>";
                pdf.Content = nested ? "/Fm Do" : text;
                using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
                var store = document.Objects;
                var tally = new RedactionTally();
                tally.AddRemovedCode(StoreReading.GetDictionary(store, new(first, 0))!, removed);
                ToUnicodePruner.Run(document, tally, budget.Token);
                var result = ToUnicodeMap.Parse(StoreReading.GetObject(store, new(map, 0)).AsStream()!.DecodeToArray());
                return tally.ToUnicodeEntriesRemoved == (removed != kept && removed <= 'C' ? 1 : 0)
                    && result.TryGetCodePoint(kept, out var actual) && actual == 'X' + (kept - 'A')
                    && result.TryGetCodePoint(removed, out _) == (removed == kept);
            },
            iter: Samples);
}
