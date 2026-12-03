// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Composition;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Tests.Composition;

/// <summary>Checks laying a paragraph format over resolved formatting: set values win, and unset values keep what was there.</summary>
public sealed class ResolvedParagraphTests
{
    /// <summary>An indent or space in points.</summary>
    private const float Length = 7F;

    /// <summary>A hyphenation count.</summary>
    private const int Count = 4;

    /// <summary>Every value a format sets wins, and a format that sets nothing keeps them all.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SetValuesWinAndUnsetValuesStay()
    {
        var format = new PdfParagraphFormat
        {
            Alignment = PdfTextAlignment.Right,
            LeftIndent = Length,
            RightIndent = Length,
            FirstLineIndent = Length,
            SpaceBefore = Length,
            SpaceAfter = Length,
            Language = "fr",
            Hyphenate = true,
            HyphenationMinimumWord = Count,
            HyphenationMinimumBefore = Count,
            HyphenationMinimumAfter = Count,
        };

        var set = ResolvedParagraph.Empty.Apply(format);
        var kept = set.Apply(new());

        await Assert.That(kept).IsEqualTo(set);
        await Assert.That(set.Alignment).IsEqualTo(PdfTextAlignment.Right);
        await Assert.That(set.RightIndent).IsEqualTo(Length);
        await Assert.That(set.Language).IsEqualTo("fr");
        await Assert.That(set.Hyphenate).IsTrue();
        await Assert.That(set.HyphenationMinimumWord).IsEqualTo(Count);
        await Assert.That(set.HyphenationMinimumBefore).IsEqualTo(Count);
        await Assert.That(set.HyphenationMinimumAfter).IsEqualTo(Count);
    }
}
