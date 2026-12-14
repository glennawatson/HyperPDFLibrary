// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Drawing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks when a stroked path is a single point, independent of its position.</summary>
public sealed class DegenerateSubpathsFuzzTests
{
    /// <summary>The square line cap.</summary>
    private const int Square = 2;

    /// <summary>A quadratic has one control and a cubic has two; only the controls the curve actually uses can leave the origin.</summary>
    [Test]
    public void OnlyActualCurveControlsCanGiveASubpathDirection() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool, Gen.OneOf(0, 1, Square)).Sample(static (x, cubic, firstMoves, secondMoves, cap) =>
        {
            var path = new PdfPathBuilder();
            path.MoveTo(x, x);
            var control = firstMoves ? x + 1 : x;
            if (cubic)
            {
                path.CubicTo(control, x, secondMoves ? x + 1 : x, x, x, x);
            }
            else
            {
                path.QuadTo(control, x, x, x);
            }

            path.Close();
            var original = path.Detach();
            var filtered = DegenerateSubpaths.Without(original, cap);
            return firstMoves || (cubic && secondMoves) || cap == 1 ? ReferenceEquals(original, filtered) : filtered.Commands.IsEmpty;
        });

    /// <summary>A bare move and a surviving segment keep their original order around a dropped dot.</summary>
    [Test]
    public void KeptCommandsPreserveTheirOrder() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (x, bareMove) =>
        {
            var path = new PdfPathBuilder();
            if (bareMove)
            {
                path.MoveTo(x, 1);
            }
            else
            {
                path.LineTo(x, 0);
                path.LineTo(x, 1);
            }

            path.MoveTo(x, 0);
            path.LineTo(x, 0);
            path.MoveTo(x, 1);
            path.LineTo(x + 1, 1);
            var original = path.Detach();
            var result = DegenerateSubpaths.Without(original, 0);
            var count = bareMove ? 1 : 1 + 1;
            return result.Commands[..count].SequenceEqual(original.Commands[..count]) && result.Commands[count..].SequenceEqual(original.Commands[(count + 1 + 1)..]);
        });
}
