// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks where lines break: soft hyphens, no-break spaces, ideographs and a hyphenator.</summary>
public sealed class LineBreakerTests
{
    /// <summary>The height of a page tall enough for every test's text.</summary>
    private const float PageHeight = 600F;

    /// <summary>A long word that does not fit on one line of the test pages.</summary>
    private const string LongWord = "Donaudampfschifffahrtsgesellschaftskapitaen";

    /// <summary>The number of ideographs, more than one line holds.</summary>
    private const int Ideographs = 60;

    /// <summary>The place the test hyphenator allows a break in the long word.</summary>
    private const int HyphenPoint = 18;

    /// <summary>A text size at which a few letters fill a line.</summary>
    private const float HugeSize = 80F;

    /// <summary>A text size at which one letter is wider than a line.</summary>
    private const float GiantSize = 300F;

    /// <summary>A word of capitals wider than a line at the huge size.</summary>
    private const string WideWord = "WWWWW";

    /// <summary>A line spacing looser than the natural one.</summary>
    private const float LooseLines = 30F;

    /// <summary>The natural distance between lines of the body text, its ascent and descent.</summary>
    private const float NaturalLines = 12.29F;

    /// <summary>How far a measured line distance may be from the expected one.</summary>
    private const float SpacingTolerance = 0.5F;

    /// <summary>More than the ascent of the body text.</summary>
    private const float BodyAscent = 8F;

    /// <summary>A soft hyphen is where a word too long for the line breaks, and a visible hyphen ends the line.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SoftHyphensBreakWithAHyphen()
    {
        var word = LongWord.Insert(HyphenPoint, "\u00AD");

        var texts = Texts(PdfParagraph.Of($"Some {word} sails"));

        await Assert.That(texts.Exists(static t => t.Text == "-")).IsTrue();
        await Assert.That(texts.Exists(static t => t.Text.Contains('\u00AD', StringComparison.Ordinal))).IsFalse();
    }

    /// <summary>A no-break space keeps the words either side of it on one line.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task NoBreakSpacesKeepWordsTogether()
    {
        const string Filler = "word word word word word word word word word word";

        var texts = Texts(PdfParagraph.Of($"{Filler} 10\u00A0kg"));
        var number = texts.Find(static t => t.Text.Contains("10", StringComparison.Ordinal))!;
        var unit = texts.Find(static t => t.Text.Contains("kg", StringComparison.Ordinal))!;

        await Assert.That(unit.Y).IsEqualTo(number.Y);
    }

    /// <summary>Text of ideographs with no spaces breaks between ideographs.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task IdeographsBreakAnywhere()
    {
        var text = new string('\u6F22', Ideographs);

        var texts = Texts(PdfParagraph.Of(text));
        var lines = new HashSet<float>();
        foreach (var command in texts)
        {
            _ = lines.Add(command.Y);
        }

        await Assert.That(lines.Count).IsGreaterThan(1);
    }

    /// <summary>A hyphenator's break points are used when hyphenation is on, and the paragraph's language is passed to it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TheHyphenatorIsAsked()
    {
        var hyphenator = new FixedHyphenator();
        var paragraph = PdfParagraph.Of($"Some {LongWord} sails") with { Format = new() { Hyphenate = true, Language = "de" } };
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, paragraph);
        var env = new LayoutEnv(composition, DateTimeOffset.UnixEpoch, false, new(new PdfComposeOptions { Hyphenator = hyphenator }, null), true);
        var layout = new DocumentLayout(env, CancellationToken.None);
        layout.Run();

        var texts = CompositionKit.TextOf(layout.Pages[0]);

        await Assert.That(hyphenator.Language).IsEqualTo("de");
        await Assert.That(texts.Exists(static t => t.Text == "-")).IsTrue();
    }

    /// <summary>A word wider than a whole line is cut between characters, and a single character too wide stays whole.</summary>
    /// <param name="word">The word.</param>
    /// <param name="size">The text size.</param>
    /// <param name="pieces">The number of lines it is expected on.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(WideWord, HugeSize, 2)]
    [Arguments("W", GiantSize, 1)]
    [Arguments("Å̊", GiantSize, 1)]
    [Arguments("W̊", GiantSize, 1)]
    public async Task WordsWiderThanALineAreCut(string word, float size, int pieces)
    {
        var texts = Texts(PdfParagraph.Of(word) with { CharacterFormat = new() { Size = size } });

        await Assert.That(texts.Select(static t => t.Y).Distinct().Count()).IsEqualTo(pieces);
        await Assert.That(string.Concat(texts.Select(static t => t.Text))).IsEqualTo(word);
    }

    /// <summary>A line of only spaces takes the height of the paragraph's empty text.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LinesOfOnlySpacesHaveHeight()
    {
        var creator = CompositionKit.CreateCreator(false);
        var pages = CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, PdfParagraph.Of("   "), PdfParagraph.Of("after"))).Pages;

        await Assert.That(CompositionKit.TextOf(pages[0]).Single().Y).IsLessThan(PageHeight - CompositionKit.Margin - BodyAscent);
    }

    /// <summary>Exact line spacing sets the distance between lines, and minimum spacing only raises it.</summary>
    /// <param name="rule">The rule.</param>
    /// <param name="spacing">The spacing.</param>
    /// <param name="expected">The expected distance between the lines.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfLineSpacingRule.Exactly, LooseLines, LooseLines)]
    [Arguments(PdfLineSpacingRule.AtLeast, LooseLines, LooseLines)]
    [Arguments(PdfLineSpacingRule.AtLeast, 1F, NaturalLines)]
    public async Task LineSpacingRulesSetTheDistanceBetweenLines(PdfLineSpacingRule rule, float spacing, float expected)
    {
        var paragraph = PdfParagraph.Of("one\ntwo") with { Format = new() { LineSpacingRule = rule, LineSpacing = spacing } };

        var texts = Texts(paragraph);

        await Assert.That(texts[0].Y - texts[1].Y).IsEqualTo(expected).Within(SpacingTolerance);
    }

    /// <summary>A hyphenator that throws is reported once, and the paragraph is laid out without hyphens.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task FailingHyphenatorsAreReported()
    {
        var paragraph = PdfParagraph.Of($"Some {LongWord} and {LongWord} sails") with { Format = new() { Hyphenate = true } };
        var creator = CompositionKit.CreateCreator(false);
        var composition = CompositionKit.Compose(creator, PageHeight, paragraph);

        var report = PdfComposer.Plan(creator, composition, new() { Hyphenator = new FailingHyphenator() }, CancellationToken.None);

        await Assert.That(report.Diagnostics.Single().Issue).IsEqualTo(PdfComposeIssue.ComponentFailed);
    }

    /// <summary>Text with no typeface in its styles is refused.</summary>
    /// <param name="text">The paragraph's text.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("words")]
    [Arguments("")]
    public async Task TextWithoutATypefaceIsRefused(string text)
    {
        var creator = CompositionKit.CreateCreator(false);
        var styles = new PdfStyleSheet();
        styles.Add(new(PdfStyleNames.Normal) { Character = new() { Size = HugeSize } });
        var composition = new PdfComposition(styles, [new PdfSection([PdfParagraph.Of(text)]) { Setup = CompositionKit.CreateSetup(PageHeight) }]);

        await Assert.That(() => PdfComposer.Plan(creator, composition, null, CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Lays a paragraph out on a narrow page.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The text of the first page.</returns>
    private static List<TextCommand> Texts(PdfParagraph paragraph)
    {
        var creator = CompositionKit.CreateCreator(false);
        return CompositionKit.TextOf(CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, paragraph)).Pages[0]);
    }

    /// <summary>A hyphenator that throws.</summary>
    private sealed class FailingHyphenator : IPdfHyphenator
    {
        /// <inheritdoc/>
        public IReadOnlyList<int> FindBreaks(string word, string? language) => throw new InvalidOperationException("broken");
    }

    /// <summary>A hyphenator that allows one break and remembers the language it was asked about.</summary>
    private sealed class FixedHyphenator : IPdfHyphenator
    {
        /// <summary>Gets the language of the last word asked about.</summary>
        public string? Language { get; private set; }

        /// <inheritdoc/>
        public IReadOnlyList<int> FindBreaks(string word, string? language)
        {
            Language = language;
            return word.Length > HyphenPoint ? [HyphenPoint] : [];
        }
    }
}
