// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks selection when characters lack text, have no outline or sit outside the requested rectangle.</summary>
public sealed class TextRegionsFuzzTests
{
    /// <summary>Selection uses cell centres for flat outlines, inserts breaks across gaps, and skips unmapped characters.</summary>
    [Test]
    public void BoundingBoxesSelectRunsWithText() => Gen.Byte.Sample(static origin =>
    {
        var cell = new PdfRectangle(origin, origin, origin + 1, origin + 1);
        var outside = new PdfRectangle(-1, -1, 0, 0);
        var shown = default(PdfTextChar) with { Box = cell, LooseBox = cell, Unicode = 'a' };
        var missing = shown with { Unicode = '\0', Kind = PdfTextCharKind.NotUnicode };
        var skipped = shown with { LooseBox = outside, Box = outside };
        var flat = cell with { Top = cell.Bottom };
        var thin = cell with { Left = cell.Right };
        PdfTextChar[] chars = [missing, skipped, shown with { Box = flat }, skipped, shown with { Box = thin }, missing];
        var mapped = Enumerable.Range(1, "aaaa".Length).ToArray();
        var page = new PdfTextPage(new PdfPage(0, default, new(null), default), chars, new int[chars.Length], null, new([], new int[chars.Length], null), "aaaa", mapped);
        var rects = new List<PdfRectangle>();
        page.GetRects(0, -1, rects);
        var words = new List<PdfTextWord>();
        page.GetWords(words);
        return page.GetTextInRectangle(cell) == "a\r\na" && words.Single().Text == page.Text && rects.Count > 0;
    });
}
