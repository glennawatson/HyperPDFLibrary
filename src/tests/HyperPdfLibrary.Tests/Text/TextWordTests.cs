// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Text;

/// <summary>Checks the words a text page splits into: their text, character ranges and boxes.</summary>
[NotInParallel]
public sealed class TextWordTests
{
    /// <summary>The number of words in two words.</summary>
    private const int TwoWords = 2;

    /// <summary>The length of "Hello" and of "World".</summary>
    private const int WordLength = 5;

    /// <summary>The index of "World" in "Hello World".</summary>
    private const int WorldStart = 6;

    /// <summary>The index of "Line2" after "Hello", CR and LF.</summary>
    private const int SecondLineStart = 7;

    /// <summary>The left of "Hello": the text x of 10 plus the 0.5 point bearing.</summary>
    private const float HelloLeft = 10.5F;

    /// <summary>The right of "Hello": five 5 point advances from 10, less the 0.5 point bearing.</summary>
    private const float HelloRight = 34.5F;

    /// <summary>The left of "World": "Hello" and a 2.5 point space from 10, plus the bearing.</summary>
    private const float WorldLeft = 38;

    /// <summary>The right of "World".</summary>
    private const float WorldRight = 62;

    /// <summary>The baseline of the first line.</summary>
    private const float Baseline = 100;

    /// <summary>The top of the glyph outlines on the first line.</summary>
    private const float GlyphTop = 107;

    /// <summary>The bottom of the second line, which is 20 points lower.</summary>
    private const float SecondBaseline = 80;

    /// <summary>The top of the second line.</summary>
    private const float SecondTop = 87;

    /// <summary>The characters of "A", an unmapped glyph and "B".</summary>
    private const int UnmappedCharCount = 3;

    /// <summary>The right of "A", an unmapped glyph and "B": three 5 point advances from 10, less the bearing.</summary>
    private const float UnmappedRight = 24.5F;

    /// <summary>The index of the first right-to-left letter in "abc" and two Hebrew letters.</summary>
    private const int HebrewStart = 4;

    /// <summary>The number of Hebrew letters.</summary>
    private const int HebrewLength = 2;

    /// <summary>The length of "abc".</summary>
    private const int AbcLength = 3;

    /// <summary>Bet and alef, the logical order of the Hebrew word.</summary>
    private static readonly string Hebrew = new([(char)0x05D1, (char)0x05D0]);

    /// <summary>A space splits two words and each box joins its own glyph boxes.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SpaceSplitsWords()
    {
        var words = Words("BT /F1 10 Tf 10 100 Td (Hello World) Tj ET");

        await Assert.That(words.Count).IsEqualTo(TwoWords);
        await Assert.That(words[0]).IsEqualTo(new("Hello", new(HelloLeft, Baseline, HelloRight, GlyphTop), 0, WordLength));
        await Assert.That(words[1]).IsEqualTo(new("World", new(WorldLeft, Baseline, WorldRight, GlyphTop), WorldStart, WordLength));
    }

    /// <summary>A generated line break splits words, and the second word's box sits on the second line.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LineBreakSplitsWords()
    {
        var words = Words("BT /F1 10 Tf 10 100 Td (Hello) Tj 0 -20 Td (Line2) Tj ET");

        await Assert.That(words.Count).IsEqualTo(TwoWords);
        await Assert.That(words[0].Text).IsEqualTo("Hello");
        await Assert.That(words[1].Text).IsEqualTo("Line2");
        await Assert.That(words[1].Start).IsEqualTo(SecondLineStart);
        await Assert.That(words[1].Count).IsEqualTo(WordLength);
        await Assert.That(words[1].Box.Bottom).IsEqualTo(SecondBaseline);
        await Assert.That(words[1].Box.Top).IsEqualTo(SecondTop);
    }

    /// <summary>A generated space splits words and its point-sized box does not stretch either of them.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task GeneratedSpaceSplitsWordsWithoutStretchingBoxes()
    {
        var page = TextTestDocument.Extract("BT /F1 10 Tf 10 100 Td (Hello) Tj 30 0 Td (World) Tj ET");
        var words = Words(page);

        await Assert.That(page.GetChar(WordLength).IsGenerated).IsTrue();
        await Assert.That(words.Count).IsEqualTo(TwoWords);
        await Assert.That(words[0].Box.Right).IsEqualTo(HelloRight);
        await Assert.That(words[1].Start).IsEqualTo(WorldStart);
        await Assert.That(words[1].Box.Left).IsGreaterThan(words[0].Box.Right);
    }

    /// <summary>A word's box is the union of its characters' boxes, and its range maps back to the page text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RangesAndBoxesMatchTheCharacters()
    {
        var page = TextTestDocument.Extract("BT /F1 10 Tf 10 100 Td (Hello World) Tj 0 -20 Td (again) Tj ET");

        foreach (var word in Words(page))
        {
            var box = default(PdfRectangle);
            for (var i = 0; i < word.Count; i++)
            {
                var charBox = page.GetChar(word.Start + i).Box;
                box = i == 0 ? charBox : box.Union(charBox);
            }

            await Assert.That(page.GetText(word.Start, word.Count)).IsEqualTo(word.Text);
            await Assert.That(word.Box).IsEqualTo(box);
        }
    }

    /// <summary>A glyph without Unicode stays inside its word, so the word's range is longer than its text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task UnmappedGlyphStaysInsideTheWord()
    {
        var words = Words("BT /F1 10 Tf 10 100 Td (A\\002B) Tj ET");

        await Assert.That(words).IsEquivalentTo([new PdfTextWord("AB", new(HelloLeft, Baseline, UnmappedRight, GlyphTop), 0, UnmappedCharCount)]);
    }

    /// <summary>A right-to-left word is in logical order and has the box of its glyphs; the word before it is unaffected.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RightToLeftWordKeepsLogicalOrder()
    {
        var page = TextTestDocument.Extract("BT /F1 10 Tf 10 100 Td (abc \\240\\241) Tj ET");
        var words = Words(page);

        await Assert.That(words.Count).IsEqualTo(TwoWords);
        await Assert.That(words[0].Text).IsEqualTo("abc");
        await Assert.That(words[0].Count).IsEqualTo(AbcLength);
        await Assert.That(words[1].Text).IsEqualTo(Hebrew);
        await Assert.That(words[1].Start).IsEqualTo(HebrewStart);
        await Assert.That(words[1].Count).IsEqualTo(HebrewLength);
        await Assert.That(words[1].Box.Left).IsEqualTo(Math.Min(page.GetChar(HebrewStart).Box.Left, page.GetChar(HebrewStart + 1).Box.Left));
    }

    /// <summary>A page with no text and a page of only whitespace have no words.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EmptyAndWhitespacePagesHaveNoWords()
    {
        await Assert.That(Words(TextTestDocument.Extract(string.Empty))).IsEmpty();
        await Assert.That(Words(TextTestDocument.Extract("BT /F1 10 Tf 10 100 Td (   ) Tj ET"))).IsEmpty();
    }

    /// <summary>The callback form reports the same ranges and boxes as the list form, in the same order.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CallbackMatchesList()
    {
        var page = TextTestDocument.Extract("BT /F1 10 Tf 10 100 Td (Hello World) Tj 0 -20 Td (again) Tj ET");
        var words = Words(page);
        var visited = new List<(PdfTextRange Range, PdfRectangle Box)>();
        page.GetWords(visited, static (list, range, box) => list.Add((range, box)));

        await Assert.That(visited.Count).IsEqualTo(words.Count);
        for (var i = 0; i < words.Count; i++)
        {
            await Assert.That(visited[i].Range).IsEqualTo(new(words[i].Start, words[i].Count));
            await Assert.That(visited[i].Box).IsEqualTo(words[i].Box);
        }
    }

    /// <summary>Missing arguments are rejected.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task NullArgumentsAreRejected()
    {
        var page = TextTestDocument.Extract("BT /F1 10 Tf 10 100 Td (Hello) Tj ET");

        await Assert.That(() => page.GetWords(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => page.GetWords(0, null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Gets the words of a content stream's page.</summary>
    /// <param name="content">The page content.</param>
    /// <returns>The words.</returns>
    private static List<PdfTextWord> Words(string content) => Words(TextTestDocument.Extract(content));

    /// <summary>Gets the words of a page.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The words.</returns>
    private static List<PdfTextWord> Words(PdfTextPage page)
    {
        var words = new List<PdfTextWord>();
        page.GetWords(words);
        return words;
    }
}
