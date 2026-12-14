// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which parts of inferred reading order change when the reader supplies language, pagination and figure options.</summary>
public sealed class InferredLayoutBuilderFuzzTests
{
    /// <summary>One more item than the stack buffer for measured heights.</summary>
    private const int LargePage = 257;

    /// <summary>A single list label does not turn a paragraph into a list.</summary>
    [Test]
    public void IsolatedLabelRemainsPartOfTheParagraph() =>
        Gen.OneOf("1.", "3.", "-").Sample(static label =>
        {
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                "/Resources << /Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> /Contents 4 0 R",
                MiniPdf.Stream(string.Empty, $"BT /F 8 Tf 5 50 Td ({label} One item alone) Tj ET"));
            using var budget = FuzzInputs.Budget();
            var page = PdfReadingStructure.InferLayout(doc, 0, new(), budget.Token);
            return page.Nodes.Any(node => node.Text.Contains(label, StringComparison.Ordinal)) && page.Nodes.All(static node => node.Role != PdfSemanticRole.List);
        });

    /// <summary>The same rectangle on many lines has one median height and no gap along either axis, regardless of scratch buffer size.</summary>
    [Test]
    public void LargeAndSmallRegionsUseTheSameGeometry() =>
        Gen.Select(Gen.OneOf(1, LargePage), Gen.Byte, Gen.Bool).Sample(static (count, top, vertical) =>
        {
            var box = new PdfViewerRect(0, top, 1, top + 1);
            var items = Enumerable.Repeat(new LayoutItem(box, 0, 0, 1), count).ToArray();
            var lines = Enumerable.Repeat(new LayoutLine(0, 1, box), count).ToArray();
            var second = vertical ? new PdfViewerRect(0, top + 1, 1, top + 1 + 1) : new PdfViewerRect(1, top, 1 + 1, top + 1);
            var builder = new InferredLayoutBuilder(PdfNodeOrigin.Inferred, 0, "x", []);
            var regions = 0;
            builder.Cut([], [], default, 0, [], ref regions);
            return regions == 0 && Math.Abs(InferredLayoutBuilder.MedianHeight(items) - 1) < float.Epsilon && Math.Abs(InferredLayoutBuilder.FindGap(lines, vertical).Width) < float.Epsilon
                && InferredLayoutBuilder.CompareTopDown(lines[0], new(0, 1, second)) < 0;
        });

    /// <summary>The longest ordered prefix ends before the first missing number; a lone item does not get a numbering style.</summary>
    [Test]
    public void OrderedListsEndAtTheFirstSkippedNumber() =>
        Gen.Int[1, FuzzInputs.MaximumTokens].Sample(static length =>
        {
            var labels = new ListLabel[length + 1];
            for (var i = 0; i < labels.Length; i++)
            {
                labels[i] = new(1, PdfListNumbering.Decimal, false, i + 1 + (i == length ? 1 : 0), 0, 1);
            }

            return InferredLayoutBuilder.LongestList(labels, 0, labels.Length, out var numbering) == length
                && numbering == (length > 1 ? PdfListNumbering.Decimal : PdfListNumbering.None);
        });

    /// <summary>Running margins repeat on every page. The page number remains an artifact even without the document-wide profile.</summary>
    [Test]
    public void PaginationDoesNotRemoveBodyText() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (offset, withProfile, guessLanguage) =>
        {
            using var doc = TaggedTestDocument.Open(InferredSamples.RunningHeadersAndFooters());
            using var budget = FuzzInputs.Budget();
            var index = offset % doc.PageCount;
            var options = new PdfLayoutInference { Pagination = withProfile ? PdfPaginationProfile.Find(doc, budget.Token) : null, GuessLanguage = guessLanguage };
            var page = PdfReadingStructure.InferLayout(doc, index, options, budget.Token);
            return page.Artifacts.Count(static node => node.Pagination == PdfPaginationKind.PageNumber) == 1
                && page.Artifacts.Count(static node => node.Pagination == PdfPaginationKind.Header) == (withProfile ? 1 : 0)
                && page.Artifacts.Count(static node => node.Pagination == PdfPaginationKind.Footer) == (withProfile ? 1 : 0)
                && page.Nodes.Any(static node => node.Text.Length != 0) && page.Artifacts.All(node => node.PageIndex == index);
        });

    /// <summary>Language guessing and a caption description change metadata, not which glyphs the inferred reading tree contains.</summary>
    [Test]
    public void OptionsPreserveReadingOrder() =>
        Gen.Select(
            Gen.OneOf(
                InferredSamples.RuledTable,
                InferredSamples.AlignedTable,
                InferredSamples.FigureWithCaption,
                InferredSamples.Sidebar,
                InferredSamples.TableListAndFigure,
                InferredSamples.NumberedList,
                InferredSamples.DashList,
                InferredSamples.Languages,
                InferredSamples.Alignments,
                InferredSamples.ImageOnlyPage),
            Gen.Bool,
            Gen.OneOf(null, string.Empty, "described")).Sample(static (create, guess, description) =>
        {
            using var doc = TaggedTestDocument.OpenWithImages(create());
            using var budget = FuzzInputs.Budget();
            var options = new PdfLayoutInference { GuessLanguage = guess, FigureAltText = (_, _, _) => description };
            var original = PdfReadingStructure.InferLayout(doc, 0);
            var page = PdfReadingStructure.InferLayout(doc, 0, options, budget.Token);
            var nodes = original.Nodes;
            if (page.NeedsTextRecognition != original.NeedsTextRecognition || nodes.Count != page.Nodes.Count)
            {
                return false;
            }

            for (var index = 0; index < nodes.Count; index++)
            {
                var before = nodes[index];
                var after = page.Nodes[index];
                List<int> earlier = [];
                List<int> later = [];
                before.CollectItems(earlier);
                after.CollectItems(later);
                if (before.Role != after.Role || before.Text != after.Text || !earlier.SequenceEqual(later) || (after.Role == PdfSemanticRole.Figure && after.AlternateText != description))
                {
                    return false;
                }
            }

            return true;
        });
}
