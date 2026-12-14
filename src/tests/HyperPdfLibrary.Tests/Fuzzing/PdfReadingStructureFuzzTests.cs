// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Accessibility;
using HyperPdfLibrary.Tests.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks semantic page selection and layout inference using generated documents and recognition words.</summary>
public sealed class PdfReadingStructureFuzzTests
{
    /// <summary>The largest generated page grid or word list.</summary>
    private const int GridSize = 48;

    /// <summary>Inference uses the supplied caption and recogniser without losing the word's confidence.</summary>
    /// <returns>The generated callbacks. Legacy delegate BeginInvoke and EndInvoke have no implementation on either target framework.</returns>
    [Test]
    public Task InferenceCallbacksReceiveThePageAndPreserveConfidence() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.OneOf("caption", "label")).SampleAsync(static async (index, guess, caption) =>
        {
            var options = PdfLayoutInference.Default with { GuessLanguage = guess, FigureAltText = static (_, _, text) => text, Pagination = PdfPaginationProfile.Empty };
            var rect = new PdfViewerRect(0, 0, 1, 1);
            var description = options.FigureAltText!.Invoke(index, rect, caption);
            PdfPageRecogniser recognise = (page, token) =>
            {
                token.ThrowIfCancellationRequested();
                return ValueTask.FromResult<IReadOnlyList<PdfOcrWord>?>([new(caption, rect, page % (GridSize + 1))]);
            };
            using var budget = FuzzInputs.Budget();
            var words = await recognise.Invoke(index, budget.Token);
            await Assert.That(words![0].Confidence).IsEqualTo((float)(index % (GridSize + 1)));
            await Assert.That(description).IsEqualTo(caption);
            await Assert.That(options.Pagination!.Count).IsEqualTo(0);
            await Assert.That(options.GuessLanguage).IsEqualTo(guess);
        });

    /// <summary>Only an image-only page asks for recognition, and empty recognition results preserve that page.</summary>
    /// <returns>The generated asynchronous reads.</returns>
    [Test]
    public Task RecogniserReplacesOnlyImagePagesWithWords() =>
        Gen.Select(Gen.Bool, Gen.OneOf(null, string.Empty, "read"), Gen.Byte).SampleAsync(
            static async (imageOnly, text, size) =>
            {
                using var document = TaggedTestDocument.Open(imageOnly ? InferredSamples.ImageOnlyPage() : TaggedSamples.Basic());
                using var budget = FuzzInputs.Budget();
                IReadOnlyList<PdfOcrWord>? words = text is null ? null : [];
                if (text is { Length: > 0 })
                {
                    words = [new(text, new(0, 0, 1 + size, 1), 1)];
                }

                var calls = 0;
                var page = await PdfReadingStructure.ReadAsync(
                    document,
                    0,
                    (index, token) =>
                    {
                        calls++;
                        token.ThrowIfCancellationRequested();
                        return ValueTask.FromResult(index == 0 ? words : null);
                    },
                    budget.Token);
                var profile = await PdfPaginationProfile.FindAsync(document, budget.Token);
                await Assert.That(calls).IsEqualTo(imageOnly ? 1 : 0);
                await Assert.That(page.Origin == PdfNodeOrigin.Ocr).IsEqualTo(imageOnly && words is { Count: > 0 });
                await Assert.That(page.NeedsTextRecognition).IsEqualTo(imageOnly && words is not { Count: > 0 });
                await Assert.That(profile.Count).IsEqualTo(0);
            },
            iter: GridSize);

    /// <summary>The layout options can change grouping, but each resulting node belongs to the requested page.</summary>
    [Test]
    public void InferredNodesAndArtifactsBelongToThePage() =>
        Gen.Select(
            Gen.OneOf(
                InferredSamples.RuledTable,
                InferredSamples.AlignedTable,
                InferredSamples.NumberedList,
                InferredSamples.DashList,
                InferredSamples.RunningHeadersAndFooters,
                InferredSamples.FigureWithCaption,
                InferredSamples.Sidebar,
                InferredSamples.Alignments,
                InferredSamples.Languages,
                InferredSamples.TableListAndFigure,
                InferredSamples.ImageOnlyPage),
            Gen.Byte,
            Gen.Bool).Sample(
            static (build, index, guessLanguage) =>
            {
                using var document = TaggedTestDocument.Open(build());
                using var budget = FuzzInputs.Budget();
                var pageIndex = index % document.PageCount;
                var profile = PdfPaginationProfile.Find(document, budget.Token);
                var options = new PdfLayoutInference { GuessLanguage = guessLanguage, Pagination = profile, FigureAltText = static (_, _, caption) => caption };
                var page = PdfReadingStructure.InferLayout(document, pageIndex, options, budget.Token);
                var items = new List<int>();
                foreach (var node in page.Nodes)
                {
                    node.CollectItems(items);
                }

                return page.PageIndex == pageIndex && page.Nodes.All(node => node.PageIndex == pageIndex && node.Origin == PdfNodeOrigin.Inferred)
                    && page.Artifacts.All(node => node.PageIndex == pageIndex) && items.TrueForAll(static item => item >= 0);
            },
            iter: GridSize);

    /// <summary>Automatic reading prefers usable tags and falls back to page layout when they are missing.</summary>
    [Test]
    public void TagsTakePrecedenceOverInferredLayout() =>
        PdfAccessibilityReportFuzzTests.Documents.Sample(
            static spec =>
            {
                using var document = TaggedTestDocument.Open(AccessibilityPdfs.Build(spec));
                using var budget = FuzzInputs.Budget();
                var tagged = PdfReadingStructure.ReadTagged(document, 0);
                var cancellable = PdfReadingStructure.ReadTagged(document, 0, budget.Token);
                var fallback = PdfReadingStructure.InferLayout(document, 0);
                var automatic = PdfReadingStructure.Read(document, 0);
                var expected = tagged.Nodes.Count > 0 ? tagged : fallback;
                var options = new PdfLayoutInference { GuessLanguage = true, Pagination = PdfPaginationProfile.Find(document, budget.Token) };
                var withOptions = PdfReadingStructure.InferLayout(document, 0, options, budget.Token);
                return tagged.Nodes.Count == cancellable.Nodes.Count && automatic.Origin == expected.Origin && automatic.PageIndex == expected.PageIndex
                    && automatic.Nodes.Select(static node => node.SpokenText).SequenceEqual(expected.Nodes.Select(static node => node.SpokenText))
                    && withOptions.Origin == PdfNodeOrigin.Inferred;
            },
            iter: GridSize);

    /// <summary>Recognition words with empty boxes or empty text are not included in the reading order.</summary>
    [Test]
    public void RecognizedItemsPointAtTheirOriginalWords() =>
        Gen.Select(Gen.OneOf("cat", "dog", "1.", string.Empty), Gen.Int[0, GridSize], Gen.Int[0, GridSize], Gen.Bool)
            .Select(static (text, left, top, empty) => new PdfOcrWord(text, new(left, top, left + (empty ? 0 : 1), top + 1), 1))
            .Array[0, GridSize].Sample(static words =>
            {
                var page = PdfReadingStructure.FromOcrWords(0, words);
                var items = new List<int>();
                foreach (var node in page.Nodes)
                {
                    node.CollectItems(items);
                }

                return page.Origin == PdfNodeOrigin.Ocr && !page.NeedsTextRecognition
                    && items.TrueForAll(index => (uint)index < (uint)words.Length && !words[index].Bounds.IsEmpty && words[index].Text.Length > 0)
                    && (items.Count != 0) == Array.Exists(words, static word => !word.Bounds.IsEmpty && word.Text.Length != 0);
            });
}
