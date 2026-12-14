// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Text;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks character ranges, geometry and search results against the same page's extracted text.</summary>
public sealed class PdfTextPageFuzzTests
{
    /// <summary>The fraction locating the midpoint between two coordinates.</summary>
    private const float Half = 0.5F;

    /// <summary>Text operands with unmapped glyphs, ligatures, combining marks, right-to-left letters and spaces.</summary>
    private static readonly string[] Operands = [string.Empty, "ABC", "x y", "\\002", "\\002Z\\002", "AB\\004\\005", "\\001", "\\003", "\\240\\241", "\\020\\021\\022"];

    /// <summary>Every mapped text index returns to the same character, and a widened range contains whole clusters.</summary>
    [Test]
    public void CharacterRangesRoundTrip() => Gen.Select(Gen.OneOf(Operands), Gen.OneOf(Operands), Gen.Bool).Sample(static (first, last, newLine) =>
    {
        var move = newLine ? "0 -15 Td" : string.Empty;
        using var document = TextTestDocument.Open(TextTestDocument.Create($"BT /F1 10 Tf 20 100 Td ({first}) Tj {move} ({last}) Tj ET").ToBytes());
        var page = PdfDocumentText.GetTextPage(document, 0);
        var range = page.GetClusterRange(0, int.MaxValue);
        if (page.CharCount != page.Chars.Length || page.GetText(0, int.MaxValue) != page.Text
            || range != new PdfTextRange(0, page.CharCount) || range != page.GetClusterRange(0, -1)
            || page.GetClusterRange(-1, 1).Count != 0 || page.GetClusterRange(0, 0).Count != 0
            || page.CharIndexFromTextIndex(-1) != -1 || page.TextIndexFromCharIndex(page.CharCount) != -1)
        {
            return false;
        }

        for (var i = 0; i < page.CharCount; i++)
        {
            var character = page.GetChar(i);
            var textIndex = page.TextIndexFromCharIndex(i);
            var span = page.GetTextSpan(i, 1);
            var cluster = page.GetClusterRange(i, 1);
            var start = page.GetClusterStart(i);
            var end = page.GetClusterEnd(i);
            if (page.Chars[i] != character || cluster != new PdfTextRange(start, end - start) || start > i || end <= i
                || page.GetBidiLevel(i) < 0 || span.IsEmpty != (textIndex < 0)
                || (textIndex >= 0 && (page.CharIndexFromTextIndex(textIndex) != i || span[0] != page.Text[textIndex])))
            {
                return false;
            }
        }

        return page.GetTextSpan(-1, 1).IsEmpty && page.GetTextSpan(0, 0).IsEmpty && page.GetText(0, 0).Length == 0;
    });

    /// <summary>Very large counts and negative counts return every rectangle from the chosen start.</summary>
    [Test]
    public void RectangleRangesClampAtPageEnd() => Gen.Select(Gen.OneOf(Operands), Gen.Bool).Sample(static (tail, reverse) =>
    {
        using var document = TextTestDocument.Open(TextTestDocument.Create($"BT /F1 10 Tf 10 100 Td (XY {tail}) Tj ET").ToBytes());
        var page = PdfDocumentText.GetTextPage(document, 0);
        var start = reverse ? page.CharCount - 1 : 1;
        var boxes = new List<PdfRectangle>();
        page.GetRects(-1, 1, boxes);
        page.GetRects(0, 0, boxes);
        page.GetRects(page.CharCount, -1, boxes);
        if (boxes.Count != 0)
        {
            return false;
        }

        var expected = new List<PdfRectangle>();
        page.GetRects(start, page.CharCount - start, expected);
        page.GetRects(start, int.MaxValue, boxes);
        var remainder = new List<PdfRectangle>();
        page.GetRects(start, -1, remainder);
        return expected.SequenceEqual(boxes) && expected.SequenceEqual(remainder);
    });

    /// <summary>Word boxes and link ranges select the printed word, in regular and bold type.</summary>
    [Test]
    public void WordsAndAddressesRetainTheirBounds() =>
        Gen.Select(Gen.OneOf("pdf", "read", "docs", "test"), Gen.Bool, Gen.Bool).Sample(static (label, email, bold) =>
        {
            var address = email ? $"a@{label}.org" : $"www.{label}.org";
            using var document = TextTestDocument.Open(TextTestDocument.Create($"BT /{(bold ? "F3" : "F1")} 10 Tf 10 100 Td (Visit {address}) Tj ET").ToBytes());
            var page = PdfDocumentText.GetTextPage(document, 0);
            var links = page.GetWebLinks();
            var link = links.Single();
            var words = new List<PdfTextWord>();
            page.GetWords(words);
            var word = words[^1];
            var visited = new List<PdfTextRange>();
            page.GetWords(visited, static (list, range, _) => list.Add(range));
            var boxes = new List<PdfRectangle>();
            page.GetWebLinkRects(link, boxes);
            var style = page.GetCharStyle(word.Start);
            var box = page.GetChar(word.Start).Box;
            var middle = new Vector2((box.Left + box.Right) * Half, (box.Top + box.Bottom) * Half);
            return ReferenceEquals(links, page.GetWebLinks()) && word.Text == address && link.Url == (email ? "mailto:" : "http://") + address
                && link.Start == word.Start && link.Count == word.Count && boxes.Single() == word.Box
                && visited[^1] == new PdfTextRange(word.Start, word.Count) && page.GetTextInRectangle(word.Box) == address
                && page.GetIndexAtPosition(middle, 0, 0) == word.Start && !page.GetChar(word.Start).IsGenerated
                && style.IsBold == bold && !style.IsItalic;
        });

    /// <summary>Prepared search on a string and page search agree after mapping text offsets to character offsets.</summary>
    [Test]
    public void PreparedAndPageSearchAgree() =>
        Gen.Select(Gen.OneOf(string.Empty, " ", "a", "aa", "a a", "A", "fi", "Word"), Gen.Byte).Sample(static (needle, flags) =>
        {
            const string content = "BT /F1 10 Tf 10 100 Td (aa a\\002A\\004 aa) Tj 0 -20 Td (Word \\003) Tj ET";
            using var document = TextTestDocument.Open(TextTestDocument.Create(content).ToBytes());
            var page = PdfDocumentText.GetTextPage(document, 0);
            const PdfTextSearchOptions all = PdfTextSearchOptions.WholeWord | PdfTextSearchOptions.MatchCase | PdfTextSearchOptions.IgnoreDiacritics
                | PdfTextSearchOptions.Consecutive | PdfTextSearchOptions.FoldCompatibility;
            var options = (PdfTextSearchOptions)flags & all;
            var prepared = PdfTextQuery.Create(needle, options);
            var ranges = new List<PdfTextMatch>();
            prepared.FindIn(page.Text, ranges, (list, first, last) =>
            {
                var start = page.CharIndexFromTextIndex(first);
                list.Add(new(start, page.CharIndexFromTextIndex(last) - start + 1));
            });
            var found = new List<PdfTextMatch>();
            page.Find(needle, options, found);
            var visited = new List<PdfTextMatch>();
            page.Find(needle, options, visited, static (list, start, count) => list.Add(new(start, count)));
            prepared.FindIn(string.Empty, ranges, static (list, first, last) => list.Add(new(first, last - first + 1)));
            return prepared.Options == options && prepared.IsEmpty == string.IsNullOrWhiteSpace(needle)
                && ranges.SequenceEqual(found) && visited.SequenceEqual(found);
        });
}
