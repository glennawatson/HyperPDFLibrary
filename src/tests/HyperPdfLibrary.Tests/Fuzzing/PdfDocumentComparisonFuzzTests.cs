// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Comparison;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that alignment accounts for each input page and separates text, pixel and metadata changes.</summary>
public sealed class PdfDocumentComparisonFuzzTests
{
    /// <summary>The square page size for comparisons.</summary>
    private const int Side = 100;

    /// <summary>The size of the lettering and the contrasting square.</summary>
    private const int Mark = 8;

    /// <summary>The number of generated small documents.</summary>
    private const int Samples = 48;

    /// <summary>The maximum number of pages in either generated sequence.</summary>
    private const int PageLimit = 4;

    /// <summary>Gets pages with overlapping words, repeat words, insertions and replacements.</summary>
    private static Gen<string[]> Pages { get; } = Gen.OneOf([string.Empty, "A C", "A B C", "X A C Y", "B B C", "Z"]).Array[1, PageLimit];

    /// <summary>Each original page and revised page appears exactly once, even across moves, deletions and insertions.</summary>
    /// <param name="cancellationToken">Cancels the comparison.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task EveryPageAccountedFor(CancellationToken cancellationToken) =>
        Gen.Select(Pages, Pages, Gen.Bool).SampleAsync(
            async (before, after, defaultThreshold) =>
            {
                using var first = MakeDocument(before, "Draft");
                using var second = MakeDocument(after, "Final");
                var options = defaultThreshold ? null : new PdfCompareOptions { PageMatchThreshold = 0F };
                var comparison = await PdfDocumentComparison.CompareAsync(first, second, options, cancellationToken);
                var beforeIndices = comparison.Pages.Where(static p => p.BeforeIndex >= 0).Select(static p => p.BeforeIndex).Order();
                var afterIndices = comparison.Pages.Where(static p => p.AfterIndex >= 0).Select(static p => p.AfterIndex);
                await Assert.That(beforeIndices.SequenceEqual(Enumerable.Range(0, before.Length))).IsTrue();
                await Assert.That(afterIndices.SequenceEqual(Enumerable.Range(0, after.Length))).IsTrue();
                var title = comparison.MetadataChanges.Single(static change => change.Field == "Title");
                await Assert.That(title).IsEqualTo(new("Title", "Draft", "Final"));
                await Assert.That(comparison.HasPageChanges).IsEqualTo(!before.SequenceEqual(after));
                foreach (var pair in comparison.Pages.Where(static p => p.BeforeIndex >= 0 && p.AfterIndex >= 0))
                {
                    await Assert.That(pair.HasTextChanges).IsEqualTo(before[pair.BeforeIndex] != after[pair.AfterIndex]);
                    await Assert.That(pair.HasVisualChanges || pair.RotationChanged).IsFalse();
                    foreach (var change in pair.TextChanges)
                    {
                        await Assert.That(change.BeforeText.Length > 0 && change.BeforeRects.Count > 0).IsEqualTo(change.Kind != PdfTextChangeKind.Inserted);
                        await Assert.That(change.AfterText.Length > 0 && change.AfterRects.Count > 0).IsEqualTo(change.Kind != PdfTextChangeKind.Deleted);
                    }
                }
            },
            iter: Samples);

    /// <summary>Reversing two distinct pages reports one move, not a deletion followed by an insertion.</summary>
    /// <param name="cancellationToken">Cancels the comparison.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task ReversedPagesAreMoved(CancellationToken cancellationToken) =>
        Gen.Char['A', 'Z'].SampleAsync(
            async letter =>
            {
                var firstText = $"First{letter}";
                var secondText = $"Second{letter}";
                using var first = MakeDocument([firstText, secondText], string.Empty);
                using var second = MakeDocument([secondText, firstText], string.Empty);
                var result = await PdfDocumentComparison.CompareAsync(first, second, null, cancellationToken);
                var moved = result.Pages.Single(static p => p.Kind == PdfPageChangeKind.Moved);
                await Assert.That(moved.BeforeIndex != moved.AfterIndex && !moved.HasTextChanges).IsTrue();
            },
            iter: PageLimit);

    /// <summary>A square changes only rendered pixels; a resized page changes the whole sheet.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task RenderedAreaMatchesChange(CancellationToken cancellationToken) =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(
            async (mark, wide, tall) =>
            {
                using var first = MakeDocument([string.Empty], string.Empty);
                using var second = MakeDocument([string.Empty], string.Empty, mark, wide, tall);
                using var leftRenderer = new PdfPageRenderer(first);
                using var rightRenderer = new PdfPageRenderer(second);
                var options = new PdfCompareOptions { BeforeRenderer = leftRenderer, AfterRenderer = rightRenderer, ChannelTolerance = 0, Scale = 1F, TileSize = Mark };
                var result = await PdfDocumentComparison.CompareAsync(first, second, options, cancellationToken);
                var page = result.Pages.Single();
                await Assert.That(result.HasPageChanges).IsEqualTo(mark || wide || tall);
                await Assert.That(page.HasVisualChanges).IsEqualTo(mark || wide || tall);
                await Assert.That(page.PixelRegions.Count > 0).IsEqualTo(page.HasVisualChanges);
                await Assert.That(page.HasTextChanges).IsFalse();
                var expected = mark ? Mark * Mark : 0;
                if (wide || tall)
                {
                    expected = (Side + (wide ? Mark : 0)) * (Side + (tall ? Mark : 0));
                }

                await Assert.That(page.ChangedPixels).IsEqualTo(expected);
            },
            iter: Samples);

    /// <summary>A renderer from a shorter document cannot supply pixels for a missing page.</summary>
    /// <param name="cancellationToken">Cancels the comparison.</param>
    /// <returns>The sampling task.</returns>
    [Test]
    public Task RendererMustHaveRequestedPage(CancellationToken cancellationToken) =>
        Gen.Char['A', 'Z'].SampleAsync(
            async letter =>
            {
                var text = letter.ToString();
                using var two = MakeDocument([text, text], text);
                using var one = MakeDocument([text], text);
                using var good = new PdfPageRenderer(two);
                using var shortRenderer = new PdfPageRenderer(one);
                var options = new PdfCompareOptions { BeforeRenderer = good, AfterRenderer = shortRenderer };
                await Assert.That(async () => await PdfDocumentComparison.CompareAsync(two, two, options, cancellationToken)).Throws<InvalidOperationException>();
            },
            iter: PageLimit);

    /// <summary>Makes a document with independent text, size and graphic changes.</summary>
    /// <param name="pages">The line of text on each page.</param>
    /// <param name="title">The document title.</param>
    /// <param name="mark">Whether to draw a black square at the bottom right.</param>
    /// <param name="wide">Whether to increase page width.</param>
    /// <param name="tall">Whether to increase page height.</param>
    /// <returns>The open document.</returns>
    private static PdfDocument MakeDocument(string[] pages, string title, bool mark = false, bool wide = false, bool tall = false)
    {
        var creator = new PdfDocumentCreator(new() { Title = title });
        var font = creator.AddBuiltInFont(AppearanceFont.Helvetica);
        foreach (var text in pages)
        {
            using var canvas = creator.BeginPage(Side + (wide ? Mark : 0), Side + (tall ? Mark : 0));
            if (mark)
            {
                canvas.FillRectangle(0F, 0F, 0F, Side - Mark, 0F, Mark, Mark);
            }

            canvas.DrawText(font, Mark, Mark, Side - Mark, text);
            _ = canvas.Finish();
        }

        return PdfDocumentReader.OpenWith(creator.ToArray(), new PdfOpenOptions { DrawingServices = ManagedTestRegistration.CreateServices() });
    }
}
