// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Text;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how extraction choices affect the same glyphs in content, layout and raw order.</summary>
public sealed class PdfTextExtractionOptionsFuzzTests
{
    /// <summary>Separately painted columns retain content order unless layout order was selected.</summary>
    [Test]
    public void OrderChoosesColumnTraversal() => Gen.Select(Gen.OneOf("a", "bb", "cat"), Gen.OneOf("d", "ee", "fox"), Gen.Bool).Sample(static (left, right, strip) =>
    {
        var content = $"BT /F1 10 Tf 10 100 Td ({left}) Tj 0 -20 Td ({right}) Tj ET BT /F1 10 Tf 150 100 Td ({right}) Tj 0 -20 Td ({left}) Tj ET";
        using var doc = TextTestDocument.Open(TextTestDocument.Create(content).ToBytes());
        var plain = new PdfTextExtractionOptions(true, strip);
        var layout = plain with { Order = PdfTextOrder.Layout };
        return plain.StripFormattingControls == strip && plain.SkipNonVisibleText && plain.HyphenMode == PdfTextHyphenMode.Join && plain.Order == PdfTextOrder.Content
            && PdfDocumentText.GetTextPage(doc, 0, plain).Text == $"{left}\r\n{right}\r\n{right}\r\n{left}"
            && PdfDocumentText.GetTextPage(doc, 0, layout).Text == $"{left} {right}\r\n{right} {left}";
    });

    /// <summary>Joining a line-end hyphen keeps its position but removes the break; raw order retains repeated strokes.</summary>
    [Test]
    public void LineEndHyphensAndRepeatedStrokes() => Gen.OneOf("pre", "long", "well").Sample(static word =>
    {
        var content = $"BT /F1 10 Tf 10 100 Td ({word}-) Tj 0 -20 Td (word) Tj ET";
        using var doc = TextTestDocument.Open(TextTestDocument.Create(content).ToBytes());
        var kept = PdfDocumentText.GetTextPage(doc, 0, new(false, false, PdfTextHyphenMode.Keep, PdfTextOrder.Content));
        var repeated = $"BT /F1 10 Tf 10 100 Td ({word}) Tj ET BT /F1 10 Tf 10.3 100 Td ({word}) Tj ET";
        using var duplicate = TextTestDocument.Open(TextTestDocument.Create(repeated).ToBytes());
        var raw = PdfDocumentText.GetTextPage(duplicate, 0, new(false, false, PdfTextHyphenMode.Join, PdfTextOrder.Raw));
        return kept.Text == $"{word}-\r\nword" && PdfDocumentText.GetTextPage(doc, 0).Text == $"{word}word"
            && raw.Text.Replace(" ", string.Empty, StringComparison.Ordinal) == $"{word}{word}" && PdfDocumentText.GetTextPage(duplicate, 0).Text == word;
    });
}
