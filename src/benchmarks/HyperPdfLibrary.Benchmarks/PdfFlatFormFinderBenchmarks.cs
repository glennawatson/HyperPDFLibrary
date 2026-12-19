// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Forms.Detection;
using HyperPdfLibrary.Render.Skia;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Benchmarks;

/// <summary>Measures finding the places to write on a printed form: rendering the page, turning it grey and scanning it for lines and boxes.</summary>
public class PdfFlatFormFinderBenchmarks
{
    /// <summary>The drawing backend the renderer paints with.</summary>
    private readonly PdfDrawingServices _drawingServices = new(new PdfRenderBackendRegistration().UseSkia());

    /// <summary>The places found, reused.</summary>
    private readonly List<PdfFormRegion> _regions = [];

    /// <summary>The finder, which keeps its buffers.</summary>
    private readonly PdfFlatFormFinder _finder = new();

    /// <summary>The open form.</summary>
    private PdfDocument _document = null!;

    /// <summary>The renderer of the form.</summary>
    private PdfPageRenderer _renderer = null!;

    /// <summary>Opens the form and finds the places once so the buffers are made.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _document = PdfDocumentReader.OpenWith(TestPdf.CreateFlatForm(), _drawingServices.PasswordlessOpenOptions);
        _renderer = new(_document);
        _ = Find();
    }

    /// <summary>Releases the form.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _renderer.Dispose();
        _document.Dispose();
    }

    /// <summary>Finds the line, the box and the comb of the printed form.</summary>
    /// <returns>The number of places found.</returns>
    [Benchmark]
    public int Find()
    {
        _regions.Clear();
        _finder.Find(_document, _renderer, 0, _regions, CancellationToken.None);
        return _regions.Count;
    }
}
