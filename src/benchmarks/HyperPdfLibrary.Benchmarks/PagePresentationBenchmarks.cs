// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Benchmarks;

/// <summary>Measures reading what a page asks for when it is shown in a presentation.</summary>
public class PagePresentationBenchmarks
{
    /// <summary>The page with a transition and a stay time.</summary>
    private const int TransitionPage = 0;

    /// <summary>The page that asks only to advance by itself.</summary>
    private const int StayPage = 1;

    /// <summary>The document, opened once.</summary>
    private PdfDocument? _document;

    /// <summary>Opens a document with a transition on its first page and only a stay time on its second.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _document = PdfDocumentReader.Open(
            MiniPdf.Build(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Dur 5 /Trans << /Type /Trans /S /Wipe /D 2 /Di 90 >> >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Dur 7 >>"),
            null);
        _ = PdfDocumentViewerPreferences.GetPresentation(_document, TransitionPage);
    }

    /// <summary>Closes the document.</summary>
    [GlobalCleanup]
    public void Cleanup() => _document?.Dispose();

    /// <summary>Reads the transition of the first page.</summary>
    /// <returns>Whether the page has a transition.</returns>
    [Benchmark(Baseline = true)]
    public bool ReadTransition() => PdfDocumentViewerPreferences.GetPresentation(_document!, TransitionPage) is not null;

    /// <summary>Reads the stay time of a page that has no transition.</summary>
    /// <returns>Whether the page asks for anything.</returns>
    [Benchmark]
    public bool ReadStayOnly() => PdfDocumentViewerPreferences.GetPresentation(_document!, StayPage) is not null;
}
