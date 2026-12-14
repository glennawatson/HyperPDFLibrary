// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Text;

/// <summary>Tests the prepared text query that finds matches in text the caller holds.</summary>
public sealed class PdfTextQueryTests
{
    /// <summary>Verifies matches cover the original text and ignore case by default.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_IgnoresCaseByDefault()
    {
        var query = PdfTextQuery.Create("fox", PdfTextSearchOptions.None);

        await Assert.That(Find(query, "The Fox saw a fox.")).IsEquivalentTo(["Fox", "fox"]);
    }

    /// <summary>Verifies the reported indexes point at the first and last character of the match in the original text.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_ReportsFirstAndLastIndexes()
    {
        const string text = "a fox";
        var query = PdfTextQuery.Create("fox", PdfTextSearchOptions.None);
        List<Match> found = [];

        query.FindIn(text, found, static (list, first, last) => list.Add(new(first, last)));

        await Assert.That(found).IsEquivalentTo([new Match(text.IndexOf('f', StringComparison.Ordinal), text.Length - 1)]);
    }

    /// <summary>Verifies matching case finds only the same letters.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MatchCase_SkipsOtherCase()
    {
        var query = PdfTextQuery.Create("fox", PdfTextSearchOptions.MatchCase);

        await Assert.That(Find(query, "The Fox saw a fox.")).IsEquivalentTo(["fox"]);
    }

    /// <summary>Verifies ignoring diacritics matches accented text, covering the accented letter.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IgnoreDiacritics_MatchesAccentedText()
    {
        var query = PdfTextQuery.Create("cafe", PdfTextSearchOptions.IgnoreDiacritics);

        await Assert.That(Find(query, "Le café")).IsEquivalentTo(["café"]);
    }

    /// <summary>Verifies whole-word matching skips a match inside a longer word.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WholeWord_SkipsPartsOfWords()
    {
        var query = PdfTextQuery.Create("cat", PdfTextSearchOptions.WholeWord);

        await Assert.That(Find(query, "concatenate cat")).IsEquivalentTo(["cat"]);
    }

    /// <summary>Verifies one query finds matches in many texts.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OneQuery_SearchesManyTexts()
    {
        var query = PdfTextQuery.Create("page", PdfTextSearchOptions.None);

        await Assert.That(Find(query, "first page")).IsEquivalentTo(["page"]);
        await Assert.That(Find(query, "no match")).IsEmpty();
        await Assert.That(Find(query, "Page two")).IsEquivalentTo(["Page"]);
    }

    /// <summary>Verifies an empty or blank query finds nothing and says it is empty.</summary>
    /// <param name="text">The query.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task BlankQuery_FindsNothing(string text)
    {
        var query = PdfTextQuery.Create(text, PdfTextSearchOptions.None);

        await Assert.That(query.IsEmpty).IsTrue();
        await Assert.That(Find(query, "some text")).IsEmpty();
    }

    /// <summary>Verifies the query keeps the options it was made with.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Options_AreKept()
    {
        const PdfTextSearchOptions options = PdfTextSearchOptions.WholeWord | PdfTextSearchOptions.MatchCase;

        await Assert.That(PdfTextQuery.Create("a", options).Options).IsEqualTo(options);
    }

    /// <summary>Verifies a missing callback is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MissingCallback_Throws()
    {
        var query = PdfTextQuery.Create("a", PdfTextSearchOptions.None);

        await Assert.That(() => query.FindIn("a", 0, null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Finds every match of a query in a text.</summary>
    /// <param name="query">The query.</param>
    /// <param name="text">The text.</param>
    /// <returns>The text of each match.</returns>
    private static List<string> Find(PdfTextQuery query, string text)
    {
        List<Match> found = [];
        query.FindIn(text, found, static (list, first, last) => list.Add(new(first, last)));
        return found.ConvertAll(match => text[match.First..(match.Last + 1)]);
    }

    /// <summary>One match.</summary>
    /// <param name="First">The first character index.</param>
    /// <param name="Last">The last character index.</param>
    private readonly record struct Match(int First, int Last);
}
