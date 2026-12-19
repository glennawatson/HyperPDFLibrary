// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms.Detection;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Forms.Detection;

/// <summary>Tests finding places to write on a printed form, through a real page rendered by the library.</summary>
public sealed class PdfFlatFormFinderTests
{
    /// <summary>How close edges must be, in points.</summary>
    private const float Tolerance = 2;

    /// <summary>The line's left end.</summary>
    private const float Left = 100;

    /// <summary>The line's height below the top.</summary>
    private const float LineDepth = 192;

    /// <summary>The box's top.</summary>
    private const float BoxTop = 240;

    /// <summary>The comb's boxes.</summary>
    private const int CombCells = 6;

    /// <summary>The places drawn.</summary>
    private const int Places = 3;

    /// <summary>The line, the box and the six character boxes are found where they are drawn.</summary>
    /// <param name="cancellationToken">Ends the test early.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_PrintedForm_FindsTheLineTheBoxAndTheComb(CancellationToken cancellationToken)
    {
        using var document = Open();
        using var renderer = new PdfPageRenderer(document);
        var regions = new List<PdfFormRegion>();

        new PdfFlatFormFinder().Find(document, renderer, 0, regions, cancellationToken);

        var line = regions.Single(static r => r.Kind == PdfFormRegionKind.Underline);
        var box = regions.Single(static r => r.Kind == PdfFormRegionKind.Box);
        var comb = regions.Single(static r => r.Kind == PdfFormRegionKind.Comb);
        await Assert.That(regions.Count).IsEqualTo(Places);
        await Assert.That(line.Bounds.Left).IsEqualTo(Left).Within(Tolerance);
        await Assert.That(line.Bounds.Bottom).IsEqualTo(LineDepth).Within(Tolerance);
        await Assert.That(box.Bounds.Top).IsEqualTo(BoxTop).Within(Tolerance);
        await Assert.That(comb.Cells).IsEqualTo(CombCells);
    }

    /// <summary>The overload that makes its own renderer finds the same places.</summary>
    /// <param name="cancellationToken">Ends the test early.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_WithoutARenderer_FindsTheSamePlaces(CancellationToken cancellationToken)
    {
        using var document = Open();
        var regions = new List<PdfFormRegion>();
        var finder = new PdfFlatFormFinder();

        finder.Find(document, 0, regions, cancellationToken);

        await Assert.That(regions.Count).IsEqualTo(Places);
        await Assert.That(() => finder.Find(null!, 0, regions, cancellationToken)).Throws<ArgumentNullException>();
    }

    /// <summary>A page that is not in the document finds nothing, and missing arguments are mistakes in the caller.</summary>
    /// <param name="cancellationToken">Ends the test early.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_PageNotThere_FindsNothing(CancellationToken cancellationToken)
    {
        using var document = Open();
        using var renderer = new PdfPageRenderer(document);
        var regions = new List<PdfFormRegion>();
        var finder = new PdfFlatFormFinder();

        finder.Find(document, renderer, document.PageCount, regions, cancellationToken);
        finder.Find(document, renderer, -1, regions, cancellationToken);

        await Assert.That(regions.Count).IsEqualTo(0);
        await Assert.That(() => finder.Find(null!, renderer, 0, regions, cancellationToken)).Throws<ArgumentNullException>();
        await Assert.That(() => finder.Find(document, null!, 0, regions, cancellationToken)).Throws<ArgumentNullException>();
        await Assert.That(() => finder.Find(document, renderer, 0, null!, cancellationToken)).Throws<ArgumentNullException>();
    }

    /// <summary>A cancelled token stops the finder before it renders.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_CancelledToken_Throws()
    {
        using var document = Open();
        using var renderer = new PdfPageRenderer(document);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var regions = new List<PdfFormRegion>();

        await Assert.That(() => new PdfFlatFormFinder().Find(document, renderer, 0, regions, cancelled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Opens the printed form with a drawing backend, which rendering a page needs.</summary>
    /// <returns>The document.</returns>
    private static PdfDocument Open() => PdfDocumentReader.OpenWith(TestPdf.CreateFlatForm(), new PdfOpenOptions { DrawingServices = ManagedTestRegistration.CreateServices() });
}
