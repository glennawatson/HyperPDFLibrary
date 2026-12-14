// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Layers;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares discrete zoom classes with the continuous half-open ranges in a PDF.</summary>
public sealed class OptionalContentZoomFuzzTests
{
    /// <summary>The scratch slots per layer, one for each endpoint.</summary>
    private const int Endpoints = 2;

    /// <summary>Each class contains exactly the magnifications the range allows.</summary>
    [Test]
    public void ClassesPreserveEveryBoundary() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (lower, upper, sample) =>
        {
            ZoomLimit[] ranges = [new(lower, upper), new(upper, lower), new(0, upper), new(lower, double.PositiveInfinity), ZoomLimit.Unlimited, new(0, -1)];
            var boundaries = OptionalContentZoom.CollectLimits(ranges, new double[ranges.Length * Endpoints]);
            var expected = ranges.SelectMany(static range => new[] { range.Min, range.Max }).Where(static v => v > 0 && double.IsFinite(v)).Distinct().Order();
            if (!boundaries.SequenceEqual(expected) || OptionalContentZoom.ClassOf(boundaries, double.NaN) != 0
                || OptionalContentZoom.CollectLimits([ZoomLimit.Unlimited], new double[Endpoints]).Length != 0)
            {
                return false;
            }

            foreach (var range in ranges)
            {
                var classes = OptionalContentZoom.ToClasses(range, boundaries);
                var layer = new PdfLayer(sample, "Layer", true) with { ZoomMin = range.Min, ZoomMax = range.Max };
                if (range.Intersect(ZoomLimit.Unlimited) != range || range.IsLimited != layer.HasZoomLimit)
                {
                    return false;
                }

                foreach (var value in new double[] { 0, lower, upper, sample, Math.BitDecrement((double)lower), Math.BitIncrement((double)upper) })
                {
                    if (value >= 0 && classes.Contains(OptionalContentZoom.ClassOf(boundaries, value)) != (range.Min <= value && value < range.Max))
                    {
                        return false;
                    }
                }
            }

            return OptionalContentZoom.ClassOf([], sample) == 0;
        });
}
