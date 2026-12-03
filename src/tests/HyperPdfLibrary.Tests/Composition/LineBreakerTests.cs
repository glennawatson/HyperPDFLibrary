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

    /// <summary>Lays a paragraph out on a narrow page.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The text of the first page.</returns>
    private static List<TextCommand> Texts(PdfParagraph paragraph)
    {
        var creator = CompositionKit.CreateCreator(false);
        return CompositionKit.TextOf(CompositionKit.Layout(CompositionKit.Compose(creator, PageHeight, paragraph)).Pages[0]);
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
