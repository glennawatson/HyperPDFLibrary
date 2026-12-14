// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that moving pages preserves only contiguous parts and that a saved part refers to the right pages.</summary>
public sealed class PdfDocumentPartTreeFuzzTests
{
    /// <summary>The greatest number of pages in a generated document.</summary>
    private const int MaxPages = 8;

    /// <summary>The metadata key identifying the recipient of a document part.</summary>
    private const string Recipient = "Recipient";

    /// <summary>A leaf maps to the surviving pages exactly when they are still in order with no gaps.</summary>
    [Test]
    public void RemappedLeavesMatchContiguousRuns() =>
        Gen.Select(Gen.Int[-1, MaxPages].Array[0, MaxPages], Gen.Int[-1, MaxPages], Gen.Int[-1, MaxPages]).Sample(static (map, first, last) =>
        {
            var leaf = PdfDocumentPartItem.Leaf(first, last);
            var tree = new PdfDocumentPartTree(PdfDocumentPartItem.Of(leaf)) { LevelNames = ["Job", Recipient], RecordLevel = 1 };
            var kept = map.Where((mapped, index) => index >= first && index <= last && mapped >= 0).ToArray();
            var mapped = tree.Remap(map);
            if (kept.Length == 0 || !kept.SequenceEqual(Enumerable.Range(kept[0], kept.Length)))
            {
                return mapped is null;
            }

            var result = mapped!.Root.Children.Single();
            return result.IsLeaf && result.FirstPage == kept[0] && result.LastPage == kept[^1] && mapped.RecordLevel == 1 && mapped.LevelNames.SequenceEqual(tree.LevelNames);
        });

    /// <summary>Metadata and page references survive saving, including singleton leaves with an implicit end page.</summary>
    [Test]
    public void SavedLeafPointsBackToEveryPageInItsRun() =>
        Gen.Select(Gen.Int[1, MaxPages], Gen.Bool, Gen.Bool, Gen.Char['A', 'Z']).Sample(static (pages, split, named, suffix) =>
        {
            var creator = new PdfDocumentCreator(new());
            for (var index = 0; index < pages; index++)
            {
                using var page = creator.BeginPage(1, 1);
                _ = page.Finish();
            }

            var metadata = new Dictionary<string, string>(StringComparer.Ordinal) { [Recipient] = suffix.ToString() };
            var first = PdfDocumentPartItem.Leaf(0, split ? 0 : pages - 1) with { Metadata = metadata };
            var root = split && pages > 1 ? PdfDocumentPartItem.Of(first, PdfDocumentPartItem.Of(PdfDocumentPartItem.Leaf(1, pages - 1))) : PdfDocumentPartItem.Of(first);
            var tree = new PdfDocumentPartTree(root) { LevelNames = named ? ["Job", "Entry"] : [], RecordLevel = 1 };
            creator.SetDocumentParts(tree);
            using var document = PdfDocumentReader.Open(creator.ToArray(), null);
            var parts = PdfDocumentWebCapture.GetDocumentParts(document)!;
            var leaf = parts.Root!.Children[0];
            if (leaf.StartPage != first.FirstPage || leaf.EndPage != first.LastPage || leaf.Metadata[Recipient] != suffix.ToString())
            {
                return false;
            }

            var name = document.Objects.Names.Intern("DPart"u8);
            for (var index = 0; index < pages; index++)
            {
                var owner = PdfDocumentPages.GetPage(document, index).Dictionary.GetDictionary(name);
                var expected = index <= first.LastPage ? leaf : parts.Root.Children[1].Children[0];
                if (!ReferenceEquals(owner, expected.Dictionary))
                {
                    return false;
                }
            }

            return parts.NodeNames.SequenceEqual(tree.LevelNames) && parts.RecordLevel == 1;
        });
}
