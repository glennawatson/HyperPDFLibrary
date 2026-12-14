// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Benchmarks;

/// <summary>
/// Measures the accessibility structure: reading the structure tree, recording a page's marked content, building the
/// tagged reading nodes and inferring an untagged page's order. Allocations come from the EventPipe trace.
/// </summary>
public class HyperPdfStructureBenchmarks
{
    /// <summary>The pages of the untagged article.</summary>
    private const int ArticlePages = 2;

    /// <summary>The tagged document.</summary>
    private PdfDocument _tagged = null!;

    /// <summary>The untagged article.</summary>
    private PdfDocument _article = null!;

    /// <summary>The tagged document's first page.</summary>
    private PdfPage _page = null!;

    /// <summary>The tagged document's structure tree.</summary>
    private PdfStructureTree _tree = null!;

    /// <summary>Opens the documents and installs a font that gives glyphs their text.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var options = new PdfOpenOptions { FontFactory = static dictionary => new StructureBenchmarkFont(dictionary) };
        _tagged = PdfDocumentReader.OpenWith(TestPdf.CreateTagged(), options);
        _article = PdfDocumentReader.OpenWith(TestPdf.CreateArticle(ArticlePages), options);
        _page = PdfDocumentPages.GetPage(_tagged, 0);
        _tree = PdfDocumentTagged.GetStructureTree(_tagged)!;
        _ = PdfDocumentTagged.GetMarkedContent(_article, 0);
    }

    /// <summary>Closes the documents.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _tagged.Dispose();
        _article.Dispose();
    }

    /// <summary>Reads the whole structure tree: elements, role maps, attributes and ids.</summary>
    /// <returns>The element count.</returns>
    [Benchmark]
    public int LoadTree() => PdfStructureTree.Load(_tagged)!.ElementCount;

    /// <summary>Runs a page's content and records each glyph with its marked content.</summary>
    /// <returns>The glyph count.</returns>
    [Benchmark]
    public int RecordMarkedContent() => MarkedContentRecorder.Record(_tagged, _page).GlyphCount;

    /// <summary>Builds a tagged page's reading nodes from the tree and its recorded content.</summary>
    /// <returns>The top-level node count.</returns>
    [Benchmark]
    public int BuildTaggedNodes()
    {
        var nodes = new List<PdfSemanticNode>();
        new TaggedNodeBuilder(_tagged, 0).Build(_tree, nodes);
        return nodes.Count;
    }

    /// <summary>Works out an untagged page's reading order from its recorded layout.</summary>
    /// <returns>The node count.</returns>
    [Benchmark]
    public int InferLayout() => PdfReadingStructure.InferLayout(_article, 0).Nodes.Count;
}
