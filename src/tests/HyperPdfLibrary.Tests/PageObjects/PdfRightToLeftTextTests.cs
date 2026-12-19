// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.PageObjects;

/// <summary>Tests putting the words of a right-to-left text object in the order they were typed.</summary>
public sealed class PdfRightToLeftTextTests
{
    /// <summary>A Hebrew word, in the order it is typed.</summary>
    private const string Shalom = "\u05E9\u05DC\u05D5\u05DD";

    /// <summary>The Hebrew word with its letters turned round, as a page draws it.</summary>
    private const string ShalomReversed = "\u05DD\u05D5\u05DC\u05E9";

    /// <summary>The page's number of pages for the plain sample.</summary>
    private const int SamplePages = 1;

    /// <summary>A right-to-left line is turned round, letter by letter.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToTyped_RightToLeftLine_ReversesTheLetters() =>
        await Assert.That(PdfRightToLeftText.ToTyped(Shalom)).IsEqualTo(ShalomReversed);

    /// <summary>Digits inside a right-to-left line are read left to right, so they keep their order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToTyped_DigitsInARightToLeftLine_KeepTheirOrder() =>
        await Assert.That(PdfRightToLeftText.ToTyped($"{Shalom} 123")).IsEqualTo($"123 {ShalomReversed}");

    /// <summary>Text with no right-to-left line, or with a left-to-right letter in it, is left as it is.</summary>
    /// <param name="drawn">The drawn text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("plain text 123")]
    [Arguments("\u05E9\u05DC\u05D5\u05DD hello")]
    [Arguments("\u05E9\u05DC\u05D5\u05DD \u3042")]
    [Arguments("")]
    public async Task ToTyped_NoRightToLeftLine_IsLeftAsItIs(string drawn) =>
        await Assert.That(PdfRightToLeftText.ToTyped(drawn)).IsEqualTo(drawn);

    /// <summary>An Arabic line is turned round, letter by letter.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToTyped_ArabicLine_ReversesTheLetters() =>
        await Assert.That(PdfRightToLeftText.ToTyped("\u0645\u0631\u062D\u0628\u0627")).IsEqualTo("\u0627\u0628\u062D\u0631\u0645");

    /// <summary>Letters in the Arabic presentation forms are turned round too.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToTyped_PresentationFormLetters_AreTurnedRound() =>
        await Assert.That(PdfRightToLeftText.ToTyped("\uFE8D\uFE8E")).IsEqualTo("\uFE8E\uFE8D");

    /// <summary>Text with no right-to-left letter comes back untouched without reading the page's text layer.</summary>
    /// <param name="cancellationToken">Ends the test early.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Typed_NoRightToLeftLetter_ReturnsTheDrawnText(CancellationToken cancellationToken)
    {
        using var document = await PdfDocumentReader.OpenAsync(TestPdf.Create(SamplePages), null, cancellationToken);

        await Assert.That(PdfRightToLeftText.Typed(document, 0, "plain text", new(0, 0, 1, 1))).IsEqualTo("plain text");
    }

    /// <summary>Missing arguments are mistakes in the caller.</summary>
    /// <param name="cancellationToken">Ends the test early.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Typed_MissingArguments_Throw(CancellationToken cancellationToken)
    {
        using var document = await PdfDocumentReader.OpenAsync(TestPdf.Create(SamplePages), null, cancellationToken);
        PdfRectangle area = new(0, 0, 1, 1);

        await Assert.That(() => PdfRightToLeftText.Typed(null!, 0, "text", area)).Throws<ArgumentNullException>();
        await Assert.That(() => PdfRightToLeftText.Typed(document, 0, null!, area)).Throws<ArgumentNullException>();
        await Assert.That(() => PdfRightToLeftText.Typed(document, 0, (PdfTextObject)null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => PdfRightToLeftText.ToTyped(null!)).Throws<ArgumentNullException>();
    }
}
