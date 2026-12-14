// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Tests.Creation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how canvas fonts split text into clusters and runs.</summary>
public sealed class CanvasFontClusterFuzzTests
{
    /// <summary>The number of generated texts.</summary>
    private const int Samples = 2000;

    /// <summary>The most pieces in a text.</summary>
    private const int MostPieces = 12;

    /// <summary>The pieces text is made of: letters, marks, selectors, joiners, flags, emoji and ignorable characters.</summary>
    private static readonly string[] Pieces =
    [
        "a", "Z", " ", "\r", "\n", "é", "́", "︎", "️", "‍", "‌", "​", "­",
        "\U0001F1E6", "\U0001F1FF", "\U0001F600", "\U0001F3FB", "\U000E0041", "\U000E0100", "⃝", "ि", "中", "\uD800", "\uDC00", "1",
        "\U000E0010", "\U000E0080", "\U000E01F0", "\U000F0000",
    ];

    /// <summary>Clusters cover the text in order, and runs put back together give the text.</summary>
    /// <param name="cancellationToken">Cancels font loading.</param>
    [Test]
    public void ClustersAndRunsCoverTheText(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var embedded = creator.EmbedFont(CreationTestKit.OpenFont());
        var builtIn = PdfCanvasFont.FromBuiltIn(creator.Builder, AppearanceFont.Helvetica);
        var source = CreationTestKit.OpenFont();
        var fonts = new[] { embedded, builtIn, embedded.WithFallbacks(builtIn), builtIn.WithFallbacks([embedded]), builtIn.WithFallbacks(Array.Empty<PdfCanvasFont>()) };
        var texts = Gen.Int[0, Pieces.Length - 1].Array[0, MostPieces].Select(static picked => string.Concat(picked.Select(static index => Pieces[index])));
        Gen.Select(texts, Gen.Int[0, fonts.Length - 1]).Sample((text, chosen) => Covers(fonts[chosen], source, text), iter: Samples);
    }

    /// <summary>An empty cluster needs no glyphs, and dropping the default fallbacks or fallbacks leaves a usable font.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task EmptyClustersAndFallbacksAreHandled()
    {
        var creator = new PdfDocumentCreator(PdfDocumentCreatorOptions.Default);
        var embedded = creator.EmbedFont(CreationTestKit.OpenFont());
        var hosted = embedded.WithFallbackHost(creator);
        ReadOnlySpan<PdfCanvasFont> none = [];
        var bare = hosted.WithFallbacks(none);
        IReadOnlyList<PdfCanvasFont> chosen = [hosted, bare];
        var listed = embedded.WithFallbacks(chosen);
        var unlisted = embedded.WithFallbacks((IReadOnlyList<PdfCanvasFont>)[]);
        var builtIn = PdfCanvasFont.FromBuiltIn(creator.Builder, AppearanceFont.Helvetica);

        List<PdfFontFallbackRun> runs = [];
        FontFallbackResolver.SplitRuns(listed, string.Empty, runs);

        await Assert.That(runs).IsEmpty();
        await Assert.That(unlisted.Fallbacks).IsEmpty();
        await Assert.That(ReferenceEquals(builtIn.WithoutDefaultFallbacks(), builtIn)).IsTrue();
        await Assert.That(FontFallbackResolver.SupportsCluster(embedded, string.Empty)).IsTrue();
        await Assert.That(FontFallbackResolver.SupportsCluster(CreationTestKit.OpenFont(), string.Empty)).IsTrue();
        await Assert.That(ReferenceEquals(hosted.WithFallbackHost(creator), hosted)).IsTrue();
        await Assert.That(ReferenceEquals(hosted.WithoutDefaultFallbacks(), hosted)).IsFalse();
        await Assert.That(bare.WithoutDefaultFallbacks().Id).IsEqualTo(embedded.Id);
        await Assert.That(listed.Fallbacks).IsEquivalentTo(chosen);
    }

    /// <summary>Walks a text cluster by cluster and splits it into runs.</summary>
    /// <param name="font">The font.</param>
    /// <param name="source">A font source.</param>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when the clusters and runs cover the text.</returns>
    private static bool Covers(PdfCanvasFont font, PdfFontSource source, string text)
    {
        var runs = font.SplitRuns(text);
        var covered = 0;
        while (covered < text.Length)
        {
            var length = FontFallbackResolver.GetNextClusterLength(text.AsSpan(covered));
            var cluster = text.AsSpan(covered, length);
            _ = FontFallbackResolver.SupportsCluster(font, cluster);
            _ = FontFallbackResolver.SupportsCluster(source, cluster);
            covered += length;
        }

        var measured = font.Measure(text, 1) >= 0 && font.GetAscent(1) > font.GetDescent(1) && font.Name.Length > 0;
        return covered == text.Length && measured && runs.Sum(static run => run.Length) == text.Length;
    }
}
