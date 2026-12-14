// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Features;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks when page geometry and survey point pairs determine a usable map.</summary>
public sealed class PdfGeoReferencingFuzzTests
{
    /// <summary>The number of translated map samples.</summary>
    private const int Samples = 100;

    /// <summary>Each transform owns its polygon and retains a finite scale across a box with extreme opposite corners.</summary>
    [Test]
    public void FittedTransformsDoNotShareMutableBounds() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (supplied, reverse) =>
        {
            double[] triangle = [0, 0, 1, 0, 0, 1];
            var geo = new PdfGeospatial(null, null, null, triangle, triangle, supplied ? triangle : [], []);
            var measure = new PdfMeasure("GEO", null, [], [], [], [], [], [], [], 1, geo);
            var end = reverse ? -double.MaxValue : double.MaxValue;
            var viewport = new PdfViewport(null, null, measure) { BoundingBox = [-end, 0, end, 1] };
            var transform = PdfGeoReferencing.CreateTransform(viewport)!;
            transform.Bounds[0] = end;
            var second = PdfGeoReferencing.CreateTransform(viewport)!;
            var world = PdfGeoReferencing.ToWorld(second, end, 0);
            const double tolerance = 1e-12;
            return Math.Abs(world.First - 1) < tolerance && Math.Abs(second.Bounds[0]) < tolerance && Math.Abs(triangle[0]) < tolerance
                && PdfGeoReferencing.CreateTransform(viewport with { BoundingBox = [0, 0, 1, double.Epsilon] }) is null
                && PdfGeoReferencing.CreateTransform(viewport with { Measure = measure with { Geo = geo with { GeoPoints = [end, end, end, end, end, end] } } }) is { } constant
                && PdfGeoReferencing.ToWorld(constant, 0, 0) == new PdfGeoPoint(end, end)
                && PdfGeoReferencing.CreateTransform(viewport with { BoundingBox = [0, 0, 1, 1], Measure = measure with { Geo = geo with { GeoPoints = [-end, 0, end, 0, 0, 1] } } }) is null;
        });

    /// <summary>Degenerate rectangles and incomplete, collinear or non-finite survey data do not define a transform.</summary>
    [Test]
    public void InvalidSurveyGeometryCannotBeFitted() =>
        Gen.Select(Gen.Byte, Gen.OneOf(double.NaN, double.NegativeInfinity, double.PositiveInfinity)).Sample(
            static (offset, invalid) =>
            {
                double[] triangle = [0, 0, 1, 0, 0, 1];
                var geo = new PdfGeospatial(null, null, null, triangle, triangle, triangle, []);
                var measure = new PdfMeasure("GEO", null, [], [], [], [], [], [], [], 1, geo);
                var valid = new PdfViewport(null, null, measure) { BoundingBox = [offset, 0, offset + 1, 1] };
                var invalidPoints = new[] { invalid, 0, 1, 0, 0, 1 };
                PdfGeospatial[] rejected =
                [
                    geo with { GeoPoints = [] },
                    geo with { GeoPoints = [.. triangle, 1] },
                    geo with { GeoPoints = invalidPoints },
                    geo with { LocalPoints = [] },
                    geo with { LocalPoints = invalidPoints },
                    geo with { LocalPoints = [0, 0, 1, 1, -1, -1] },
                    geo with { Bounds = [1] },
                ];
                PdfViewport[] boxes =
                [
                    valid with { Measure = null },
                    valid with { Measure = measure with { Geo = null } },
                    valid with { BoundingBox = [] },
                    valid with { BoundingBox = [0, invalid, 1, 1] },
                    valid with { BoundingBox = [offset, 0, offset, 1] },
                    valid with { BoundingBox = [0, offset, 1, offset] },
                ];
                var transform = PdfGeoReferencing.CreateTransform(valid)!;
                return PdfGeoReferencing.IsInBounds(transform, offset, 0) && !PdfGeoReferencing.IsInBounds(transform, offset + 1, 1)
                    && Array.TrueForAll(boxes, static box => PdfGeoReferencing.CreateTransform(box) is null)
                    && Array.TrueForAll(rejected, data => PdfGeoReferencing.CreateTransform(valid with { Measure = measure with { Geo = data } }) is null);
            },
            iter: Samples);
}
