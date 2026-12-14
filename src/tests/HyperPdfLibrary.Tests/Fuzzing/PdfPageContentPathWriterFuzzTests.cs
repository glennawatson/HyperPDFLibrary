// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the operands, closing operators and winding rules of regenerated paths and detached clips.</summary>
public sealed class PdfPageContentPathWriterFuzzTests
{
    /// <summary>The last operator reflects the two independent winding rules for painting and clipping.</summary>
    [Test]
    public void SegmentGeometryAndPaintModeArePreserved() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (x, close, odd, includeClip) =>
        {
            PdfPathSegment[] segments =
            [
                new(PdfPathSegmentKind.MoveTo, x, 0, 0, 0, 0, 0),
                new(PdfPathSegmentKind.LineTo, 1, x, 0, 0, 0, 0),
                new(PdfPathSegmentKind.CurveTo, x, 0, 1, x, 1, 0),
                new(PdfPathSegmentKind.Rectangle, 0, 1, x, 1, 0, 0),
                default,
                new(PdfPathSegmentKind.Close, 0, 0, 0, 0, 0, 0),
            ];
            var geometry = string.Create(CultureInfo.InvariantCulture, $"{x} 0 m\n1 {x} l\n{x} 0 1 {x} 1 0 c\n0 1 {x} 1 re\nh\n");
            var builder = default(PdfContentBuilder);
            try
            {
                foreach (var clip in Enum.GetValues<PdfClipMode>())
                {
                    var clipOperator = clip switch { PdfClipMode.EvenOdd => "W*\n", PdfClipMode.NonZero => "W\n", _ => string.Empty };
                    foreach (var mode in Enum.GetValues<PdfPathPaintMode>())
                    {
                        var item = new PdfPathObject { Segments = segments, PaintMode = mode, ClosesPath = close, EvenOddFill = odd, Clip = clip };
                        var start = builder.Length;
                        PdfPageContentPathWriter.WritePath(ref builder, item, includeClip);
                        var expected = $"{geometry}{(includeClip ? clipOperator : string.Empty)}{Paint(mode, close, odd)}\n";
                        if (Encoding.ASCII.GetString(builder.WrittenSpan[start..]) != expected)
                        {
                            return false;
                        }

                        start = builder.Length;
                        PdfPageContentPathWriter.WriteClipOnly(ref builder, item);
                        if (Encoding.ASCII.GetString(builder.WrittenSpan[start..]) != (clip == PdfClipMode.None ? string.Empty : $"{geometry}{clipOperator}n\n"))
                        {
                            return false;
                        }
                    }
                }

                var before = builder.Length;
                PdfPageContentPathWriter.WriteClipOnly(ref builder, new PdfTextObject());
                return builder.Length == before;
            }
            finally
            {
                builder.Dispose();
            }
        });

    /// <summary>Spells the paint operator from the mode and the two modifiers.</summary>
    /// <param name="mode">The paint mode.</param>
    /// <param name="close">Whether to close the subpath.</param>
    /// <param name="odd">Whether to use even-odd filling.</param>
    /// <returns>The PDF operator.</returns>
    private static string Paint(PdfPathPaintMode mode, bool close, bool odd)
    {
        var op = mode switch
        {
            PdfPathPaintMode.Stroke => close ? "s" : "S",
            PdfPathPaintMode.Fill => "f",
            PdfPathPaintMode.FillStroke => close ? "b" : "B",
            _ => "n",
        };
        return odd && mode is PdfPathPaintMode.Fill or PdfPathPaintMode.FillStroke ? $"{op}*" : op;
    }
}
