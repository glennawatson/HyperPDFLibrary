// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.Tests.Text;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks article extraction order independently of the order of the text on the page.</summary>
public sealed class TextArticlesFuzzTests
{
    /// <summary>Missing and off-page beads are ignored while nonempty bead texts keep the author's order.</summary>
    [Test]
    public void BeadOrderDeterminesTextOrder() => Gen.Select(Gen.OneOf("News", "Today", "Read"), Gen.Bool).Sample(static (word, reverse) =>
    {
        using var document = TextTestDocument.Open(TextTestDocument.Create($"BT /F1 10 Tf 10 100 Td ({word}) Tj 0 -20 Td (More) Tj ET").ToBytes());
        var page = PdfDocumentText.GetTextPage(document, 0);
        var words = new List<PdfTextWord>();
        page.GetWords(words);
        var first = words[reverse ? 1 : 0];
        var last = words[reverse ? 0 : 1];
        PdfThread[] threads = [new(null, [new(0, null), new(1, null), new(0, first.Box), new(0, default(HyperPdfLibrary.Objects.PdfRectangle)), new(0, last.Box)], page.Page.Dictionary)];
        return TextArticles.Read(threads, 0, page) == $"{first.Text}\r\n{last.Text}" && TextArticles.Read(threads, 1, page) is null;
    });
}
