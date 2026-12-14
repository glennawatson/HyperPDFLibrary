// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the operators and geometry of annotation appearance paths.</summary>
public sealed class PdfAppearancesFuzzTests
{
    /// <summary>The error allowed for rotating an arrow arm in single precision.</summary>
    private const float Tolerance = 0.0001F;

    /// <summary>The number of points in the second stroke.</summary>
    private const int Segment = 2;

    /// <summary>A dot is an explicit zero-length segment, and an incomplete stroke never changes the preceding paths.</summary>
    [Test]
    public void StrokeOperatorsMatchTheCompletedStrokes() =>
        Gen.Select(Gen.Byte, Gen.UInt, Gen.OneOf(0, -1, int.MaxValue)).Sample(static (width, color, trailing) =>
        {
            var builder = default(PdfContentBuilder);
            try
            {
                PdfAppearances.SetColors(ref builder, color);
                PdfAppearances.SetRoundLine(ref builder, width);
                PdfAppearances.AddStrokes(ref builder, [], []);
                PdfAppearances.AddStrokes(ref builder, [Vector2.Zero, Vector2.UnitX, Vector2.UnitY], [1, Segment, trailing]);
                var commands = Encoding.ASCII.GetString(builder.WrittenSpan);
                return commands.EndsWith("0 0 m\n0 0 l\n1 0 m\n0 1 l\n", StringComparison.Ordinal)
                    && commands.Contains(" rg\n", StringComparison.Ordinal) && commands.Contains(" RG\n", StringComparison.Ordinal);
            }
            finally
            {
                builder.Dispose();
            }
        });

    /// <summary>A cloud closes in either winding direction, and its arrow arms are equidistant from the tip.</summary>
    [Test]
    public void CloudAndArrowGeometryScaleWithTheInput() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (width, distance, reverse) =>
        {
            var builder = default(PdfContentBuilder);
            try
            {
                PdfAppearances.AddCloud(ref builder, [], width);
                if (builder.Length != 0)
                {
                    return false;
                }

                var tip = new Vector2(width, distance);
                Vector2[] corners = [tip, tip + Vector2.UnitX, tip + Vector2.One, tip, tip];
                if (reverse)
                {
                    Array.Reverse(corners);
                }

                PdfAppearances.AddCloud(ref builder, corners, width);
                var arrow = PdfAppearances.OpenArrowHead(tip, tip + Vector2.UnitX, distance);
                return builder.WrittenSpan.EndsWith("h\n"u8) && PdfAppearances.CloudMargin(width) > width
                    && Math.Abs(Vector2.Distance(tip, arrow.First) - distance) < Tolerance && Math.Abs(Vector2.Distance(tip, arrow.Second) - distance) < Tolerance
                    && PdfAppearances.Toward(tip, 0, distance) == tip + (distance * Vector2.UnitX);
            }
            finally
            {
                builder.Dispose();
            }
        });
}
