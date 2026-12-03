// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks the text each kind of field shows.</summary>
public sealed class FieldContextTests
{
    /// <summary>The number the page shows.</summary>
    private const int Display = 4;

    /// <summary>The number of pages.</summary>
    private const int Pages = 9;

    /// <summary>The section's number.</summary>
    private const int Section = 2;

    /// <summary>The number of pages of the section.</summary>
    private const int SectionPages = 3;

    /// <summary>The page's place in the file.</summary>
    private const int Physical = 7;

    /// <summary>Each field shows its value in its own format, or the page's.</summary>
    /// <param name="kind">The field's kind.</param>
    /// <param name="format">The field's number format, or <see langword="null"/> for the page's.</param>
    /// <param name="expected">The text.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(PdfFieldKind.PageNumber, null, "iv")]
    [Arguments(PdfFieldKind.PageNumber, PdfNumberFormat.Decimal, "4")]
    [Arguments(PdfFieldKind.PageCount, null, "9")]
    [Arguments(PdfFieldKind.SectionNumber, PdfNumberFormat.UpperRoman, "II")]
    [Arguments(PdfFieldKind.SectionPageCount, null, "3")]
    [Arguments(PdfFieldKind.PhysicalPageNumber, null, "7")]
    [Arguments(PdfFieldKind.Title, null, "Report")]
    [Arguments(PdfFieldKind.Author, null, "Ann")]
    public async Task FieldsShowTheirValue(PdfFieldKind kind, PdfNumberFormat? format, string expected) =>
        await Assert.That(Context("Report", "Ann").GetText(new(kind) { NumberFormat = format })).IsEqualTo(expected);

    /// <summary>A date shows in its own format or the default one, and a missing title or author shows nothing.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task DatesTitlesAndAuthorsHaveDefaults()
    {
        var context = Context(null, null);

        await Assert.That(context.GetText(new(PdfFieldKind.Date) { DateFormat = "yyyy" })).IsEqualTo("2026");
        await Assert.That(context.GetText(new(PdfFieldKind.Date))).Contains("2026");
        await Assert.That(context.GetText(new(PdfFieldKind.Title))).IsEmpty();
        await Assert.That(context.GetText(new(PdfFieldKind.Author))).IsEmpty();
    }

    /// <summary>A count of pages makes the layout run again until it settles, and other fields do not.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PageCountsAskForAnotherPass()
    {
        var counted = new LayoutShared(PdfComposeOptions.Default, null);
        var numbered = new LayoutShared(PdfComposeOptions.Default, null);

        _ = (Context(null, null) with { Shared = counted }).GetText(new(PdfFieldKind.SectionPageCount));
        _ = (Context(null, null) with { Shared = numbered }).GetText(PdfField.PageNumber);

        await Assert.That(counted.UsesForwardValues).IsTrue();
        await Assert.That(numbered.UsesForwardValues).IsFalse();
    }

    /// <summary>A command with no place has no height and no anchor.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CommandsWithNoPlaceHaveNoHeight()
    {
        var command = new LayerCommand("Notes", true);

        await Assert.That(float.IsNaN(command.High)).IsTrue();
        await Assert.That(float.IsNaN(command.AnchorY)).IsTrue();
    }

    /// <summary>Makes the values of a page in lower Roman numerals.</summary>
    /// <param name="title">The document's title.</param>
    /// <param name="author">The document's author.</param>
    /// <returns>The values.</returns>
    private static FieldContext Context(string? title, string? author) =>
        new(Display, PdfNumberFormat.LowerRoman, Pages, Section, SectionPages, new(2026, 12, 3, 0, 0, 0, TimeSpan.Zero), title, author) { PhysicalNumber = Physical };
}
