// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how each command indexes its controls and endpoint.</summary>
public sealed class PdfPathCommandFuzzTests
{
    /// <summary>Valid indexes return controls followed by the endpoint; other indexes are rejected.</summary>
    [Test]
    public void PointsAreOrderedAndBounded() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (x, y) =>
    {
        var end = new PdfPoint(x, y);
        var first = new PdfPoint(x + 1, y);
        var second = new PdfPoint(x, y + 1);
        foreach (var kind in Enum.GetValues<PdfPathCommandKind>())
        {
            var command = new PdfPathCommand(kind, end, first, second);
            PdfPoint[] points = kind switch
            {
                PdfPathCommandKind.MoveTo or PdfPathCommandKind.LineTo => [end],
                PdfPathCommandKind.QuadraticTo => [first, end],
                PdfPathCommandKind.CubicTo => [first, second, end],
                _ => [],
            };
            if (command.PointCount != points.Length || !Rejects(command, -1) || !Rejects(command, points.Length))
            {
                return false;
            }

            for (var index = 0; index < points.Length; index++)
            {
                if (command.GetPoint(index) != points[index])
                {
                    return false;
                }
            }
        }

        return true;
    });

    /// <summary>Tests an index outside the command's point range.</summary>
    /// <param name="command">The command.</param>
    /// <param name="index">The invalid index.</param>
    /// <returns>Whether the command rejected the index.</returns>
    private static bool Rejects(PdfPathCommand command, int index)
    {
        try
        {
            _ = command.GetPoint(index);
            return false;
        }
        catch (ArgumentOutOfRangeException)
        {
            return true;
        }
    }
}
