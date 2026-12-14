// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which page paths contribute borders to inferred tables.</summary>
public sealed class RulingCollectorFuzzTests
{
    /// <summary>The shortest accepted border, in points.</summary>
    private const int MinimumLength = 6;

    /// <summary>The greatest accepted thickness, in points.</summary>
    private const int MaximumThickness = 3;

    /// <summary>The number of borders the page collector can retain.</summary>
    private const int PageLimit = 4096;

    /// <summary>The number of commands the collector accepts from one path.</summary>
    private const int PathLimit = 512;

    /// <summary>Filled rectangles must meet both size thresholds after transformation, in either orientation.</summary>
    [Test]
    public void FillUsesViewerSpaceBounds() =>
        Gen.Select(Gen.Byte, Gen.Short, Gen.Short).Sample(static (extra, x, y) =>
        {
            var move = Matrix3x2.CreateTranslation(x, y);
            var path = new PdfPathBuilder();
            var length = MinimumLength + extra;
            path.AddRect(new(0, 0, length, MaximumThickness));
            path.AddRect(new(0, 0, MaximumThickness, length));
            path.AddRect(new(0, 0, MinimumLength - 1, 1));
            path.AddRect(new(0, 0, length, MaximumThickness + 1));
            List<LayoutRuling> found = [];
            RulingCollector.AddFilled(path.Detach(), move, found);
            LayoutRuling[] expected = [new(new(x, y, x + length, y + MaximumThickness), true), new(new(x, y, x + MaximumThickness, y + length), false)];
            return found.SequenceEqual(expected);
        });

    /// <summary>Curves leave the stroke cursor at their endpoint. Diagonal segments and thick strokes are not borders.</summary>
    [Test]
    public void StrokeTracksCurvesAndClosure() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (extra, thick) =>
        {
            var end = MinimumLength + extra;
            var path = new PdfPathBuilder();
            path.MoveTo(0, 0);
            path.QuadTo(end, 0, end, end);
            path.LineTo(0, end);
            path.Close();
            path.CubicTo(0, end, end, 0, end, end);
            path.LineTo(0, 0);
            List<LayoutRuling> found = [];
            const int width = 2;
            RulingCollector.AddStroked(path.Detach(), Matrix3x2.Identity, thick ? MaximumThickness + 1 : width, found);
            LayoutRuling[] expected = [new(new(0, end - 1, end, end + 1), true), new(new(-1, 0, 1, end), false)];
            return thick ? found.Count == 0 : found.SequenceEqual(expected);
        });

    /// <summary>Short, curved and nonrectangular contours are ignored independently of neighbouring contours.</summary>
    [Test]
    public void FillRequiresFourCorners() =>
        Gen.Byte.Sample(static extra =>
        {
            var end = MinimumLength + extra;
            var path = new PdfPathBuilder();
            path.MoveTo(0, 0);
            path.QuadTo(0, 1, end, 1);
            path.CubicTo(end, 0, 0, 1, 0, 0);
            path.MoveTo(0, 0);
            path.LineTo(end, 0);
            path.MoveTo(0, 0);
            path.LineTo(1, 0);
            path.LineTo(end, 1);
            path.LineTo(0, 1);
            path.MoveTo(0, 0);
            path.LineTo(end, 1);
            path.LineTo(end, MaximumThickness);
            path.LineTo(0, MaximumThickness);
            path.MoveTo(0, 0);
            for (var point = 0; point < MinimumLength; point++)
            {
                path.LineTo(end, 1);
            }

            List<LayoutRuling> found = [];
            RulingCollector.AddFilled(path.Detach(), Matrix3x2.Identity, found);
            return found.Count == 0;
        });

    /// <summary>Empty and oversized paths cannot add borders. A multi-contour path may fill the last slot but cannot exceed it.</summary>
    [Test]
    public void BothCollectorsRespectPageAndPathLimits() =>
        Gen.Byte.Sample(static extra =>
        {
            var path = new PdfPathBuilder();
            for (var index = 0; index <= PathLimit + extra; index++)
            {
                path.LineTo(MinimumLength, 1);
            }

            List<LayoutRuling> found = [];
            CollectBoth(PdfPath.Empty, found);
            CollectBoth(path.Detach(), found);
            if (found.Count != 0)
            {
                return false;
            }

            var rectangle = new PdfRect(0, 0, MinimumLength + extra, 1);
            path.AddRect(rectangle);
            path.AddRect(rectangle);
            var bars = path.Detach();
            found.AddRange(new LayoutRuling[PageLimit - 1]);
            CollectBoth(bars, found);
            RulingCollector.AddFilled(bars, Matrix3x2.Identity, found);
            return found.Count == PageLimit && found[^1].IsHorizontal;
        });

    /// <summary>Passes one path through the fill and stroke collectors.</summary>
    /// <param name="path">The path.</param>
    /// <param name="found">The page's retained borders.</param>
    private static void CollectBoth(PdfPath path, List<LayoutRuling> found)
    {
        RulingCollector.AddFilled(path, Matrix3x2.Identity, found);
        RulingCollector.AddStroked(path, Matrix3x2.Identity, 1, found);
    }
}
