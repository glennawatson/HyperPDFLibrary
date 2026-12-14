// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks viewport metadata and affine fits against maps with known coordinates.</summary>
public sealed class PdfDocumentMeasureFuzzTests
{
    /// <summary>The number of generated maps.</summary>
    private const int Samples = 100;

    /// <summary>Rounding tolerance for the affine fit.</summary>
    private const double Tolerance = 0.000001;

    /// <summary>The measurement dictionary object in a single-page fixture.</summary>
    private const int MeasureObject = 4;

    /// <summary>Cancellation after loading is reported by the task. An invalid page is an argument error.</summary>
    /// <returns>The completed viewport checks.</returns>
    [Test]
    public Task ReadyViewportsDistinguishCancellationFromInvalidArguments() =>
        Gen.Bool.SampleAsync(static async present =>
        {
            using var doc = StructureDocuments.OpenPage(string.Empty, present ? "/VP [<< >>]" : string.Empty);
            using var stopped = new CancellationTokenSource();
            await stopped.CancelAsync();
            var page = PdfDocumentPages.GetPage(doc, 0);
            var cancelled = PdfDocumentMeasure.ViewportsReady(doc, page, stopped.Token);
            await Assert.That(async () => await cancelled).Throws<OperationCanceledException>();
            await Assert.That(async () => await PdfDocumentMeasure.ViewportsReady(doc, null!, CancellationToken.None)).Throws<ArgumentNullException>();
            await Assert.That((await PdfDocumentMeasure.ViewportsReady(doc, page, CancellationToken.None)).Length).IsEqualTo(present ? 1 : 0);
        });

    /// <summary>Missing coordinate systems and mixed point arrays do not create invented coordinates or units.</summary>
    [Test]
    public void MissingViewportValuesStayAbsent() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (geo, display, code) =>
        {
            var system = display ? string.Create(CultureInfo.InvariantCulture, $"/DCS << /Type /PROJCS /EPSG {code} >>") : string.Empty;
            using var doc = StructureDocuments.OpenPage(
                string.Empty,
                "/VP [<< /Measure 4 0 R /BBox [0 null] >> << >>]",
                $"<< {(geo ? "/Subtype /GEO" : string.Empty)} /X [<< >>] /GPTS [0 null] {system} >>");
            var views = PdfDocumentMeasure.GetViewports(doc, PdfDocumentPages.GetPage(doc, 0));
            var measure = PdfDocumentMeasure.ReadMeasure(doc, StructureDocuments.Dictionary(doc, MeasureObject));
            var coordinates = measure.Geo;
            return views[0].BoundingBox.Length == 0 && views[1].Measure is null && measure.Subtype == (geo ? "GEO" : "RL")
                && measure.X.Single().Unit.Length == 0 && (geo ? coordinates is { GeoPoints.Length: 0, Epsg: null } : coordinates is null)
                && coordinates?.DisplayCoordinateSystem?.Epsg == (geo && display ? code : null);
        });

    /// <summary>Moving the world origin changes the fitted position but not the page bounds or measurement units.</summary>
    /// <param name="cancellationToken">Cancels the viewport load.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task AffineMapKeepsOriginAndUnits(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).SampleAsync(
            async (x, y, inside) =>
            {
                var points = string.Create(CultureInfo.InvariantCulture, $"{x} {y} {x + 1} {y} {x} {y + 1}");
                using var document = StructureDocuments.OpenPage(
                    string.Empty,
                    "/VP [false << /Name (Map) /BBox [0 0 1 1] /Measure 4 0 R >>]",
                    $"<< /Subtype /GEO /LPTS [0 0 1 0 0 1] /GPTS [{points}] /GCS << /Type /GEOGCS /EPSG 4326 >> /DCS << /Type /PROJCS >> /PDU [/M] /X [0 << /U (m) /C 1 /D 1 >>] >>");
                var viewport = (await PdfDocumentMeasure.GetViewportsAsync(document, 0, cancellationToken)).Single();
                var transform = PdfGeoReferencing.CreateTransform(viewport)!;
                var position = inside ? 1 : -1;
                var world = PdfGeoReferencing.ToWorld(transform, position, 0);
                var measure = viewport.Measure!;
                var geo = measure.Geo!;
                await Assert.That(Math.Abs(world.First - (x + position)) < Tolerance && Math.Abs(world.Second - y) < Tolerance).IsTrue();
                await Assert.That(PdfGeoReferencing.IsInBounds(transform, position, 0)).IsEqualTo(inside);
                await Assert.That(geo.DisplayCoordinateSystem).IsEqualTo(new("PROJCS", null, null, null));
                await Assert.That(geo.DisplayUnits.Single()).IsEqualTo("M");
                await Assert.That(measure.X.Single()).IsEqualTo(new("m", 1, "D", 1, false, ",", ".", " ", " ", "S"));
            },
            iter: Samples);
}
