// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Creation;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Creation;

/// <summary>Checks remapping, checking and writing document part hierarchies.</summary>
public sealed class PdfDocumentPartTreeTests
{
    /// <summary>The number of pages of the test documents.</summary>
    private const int Pages = 5;

    /// <summary>The last page of the test documents.</summary>
    private const int LastPage = 4;

    /// <summary>A third page.</summary>
    private const int ThirdPage = 2;

    /// <summary>A nesting deeper than hierarchies are written.</summary>
    private const int TooDeep = 70;

    /// <summary>The metadata key of the writing test.</summary>
    private const string Recipient = "Recipient";

    /// <summary>Leaves follow their pages, are dropped when their pages are removed or split up, and keep page order.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task LeavesFollowTheirPages()
    {
        var tree = new PdfDocumentPartTree(PdfDocumentPartItem.Of(
            PdfDocumentPartItem.Leaf(0, 1),
            PdfDocumentPartItem.Leaf(ThirdPage, ThirdPage + 1),
            PdfDocumentPartItem.Of(PdfDocumentPartItem.Leaf(LastPage, LastPage)),
            PdfDocumentPartItem.Of(PdfDocumentPartItem.Leaf(-1, Pages + 1)),
            PdfDocumentPartItem.Of(PdfDocumentPartItem.Leaf(LastPage + 1, LastPage + 1))));

        // Page 4 moves first, pages 0 and 1 follow it, page 2 is removed and page 3 moves last, so the leaf of all pages is split up.
        var remapped = tree.Remap([1, ThirdPage, -1, LastPage, 0])!;
        var parts = remapped.Root.Children;

        await Assert.That(parts.Count).IsEqualTo(ThirdPage + 1);
        await Assert.That(parts[0].Children[0].FirstPage).IsEqualTo(0);
        await Assert.That(parts[1].FirstPage).IsEqualTo(1);
        await Assert.That(parts[1].LastPage).IsEqualTo(ThirdPage);
        await Assert.That(parts[ThirdPage].FirstPage).IsEqualTo(LastPage);
    }

    /// <summary>A hierarchy whose pages are all removed, or whose leaf is split up, is gone.</summary>
    /// <param name="map">The new index of each old page.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(new[] { -1, -1 })]
    [Arguments(new[] { 1, 0 })]
    public async Task HierarchiesWithNoPartsLeftAreGone(int[] map)
    {
        var tree = new PdfDocumentPartTree(PdfDocumentPartItem.Of(PdfDocumentPartItem.Leaf(0, 1)));

        await Assert.That(tree.Remap(map)).IsNull();
    }

    /// <summary>Remapping through no map is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RemappingThroughNoMapIsRefused() =>
        await Assert.That(static () => new PdfDocumentPartTree(PdfDocumentPartItem.Leaf(0, 0)).Remap(null!)).Throws<ArgumentNullException>();

    /// <summary>Hierarchies whose leaves overlap, go back, run past the pages or nest too deeply are refused.</summary>
    /// <param name="kind">What is wrong with the hierarchy.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("overlap")]
    [Arguments("backwards")]
    [Arguments("past")]
    [Arguments("deep")]
    public async Task BadHierarchiesAreRefused(string kind)
    {
        var root = kind switch
        {
            "overlap" => PdfDocumentPartItem.Of(PdfDocumentPartItem.Leaf(0, 1), PdfDocumentPartItem.Leaf(1, ThirdPage)),
            "backwards" => PdfDocumentPartItem.Leaf(1, 0),
            "past" => PdfDocumentPartItem.Leaf(0, Pages),
            _ => Nested(TooDeep),
        };
        var builder = Builder();

        await Assert.That(() => DocumentPartTreeWriter.Write(builder, new(root))).Throws<ArgumentException>();
    }

    /// <summary>A leaf of several pages has an end page, a part's metadata is written, and pages name their part.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task RangesAndMetadataAreWritten()
    {
        var builder = Builder();
        var ann = PdfDocumentPartItem.Leaf(0, 1) with { Metadata = new Dictionary<string, string>(StringComparer.Ordinal) { [Recipient] = "Ann" } };
        var tree = new PdfDocumentPartTree(PdfDocumentPartItem.Of(ann, PdfDocumentPartItem.Leaf(ThirdPage, LastPage))) { LevelNames = ["Job", Recipient], RecordLevel = 1 };
        DocumentPartTreeWriter.Write(builder, tree);
        using var document = PdfDocumentReader.Open(builder.ToArray(), null);
        var top = PdfDocumentWebCapture.GetDocumentParts(document)!.Root!;

        await Assert.That(top.Children[0].Metadata[Recipient]).IsEqualTo("Ann");
        await Assert.That(top.Children[0].EndPage).IsEqualTo(1);
        await Assert.That(top.Children[1].EndPage).IsEqualTo(LastPage);
    }

    /// <summary>A page whose object is not a dictionary is skipped when pages are marked with their part.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task PagesThatAreNotDictionariesAreSkipped()
    {
        var builder = Builder();
        builder.Set(builder.GetPageId(0), PdfValue.FromInteger(0));

        DocumentPartTreeWriter.Write(builder, new(PdfDocumentPartItem.Leaf(0, 0)));

        await Assert.That(builder.GetPageDictionary(0)).IsNull();
    }

    /// <summary>Makes a builder with the test pages.</summary>
    /// <returns>The builder.</returns>
    private static PdfDocumentBuilder Builder()
    {
        var builder = new PdfDocumentBuilder();
        for (var i = 0; i < Pages; i++)
        {
            _ = builder.AddSheet(1F, 1F, []);
        }

        return builder;
    }

    /// <summary>Makes parts nested one in another.</summary>
    /// <param name="depth">How many parts deep.</param>
    /// <returns>The outer part.</returns>
    private static PdfDocumentPartItem Nested(int depth)
    {
        var item = PdfDocumentPartItem.Leaf(0, 0);
        for (var i = 0; i < depth; i++)
        {
            item = PdfDocumentPartItem.Of(item);
        }

        return item;
    }
}
