// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks grouped points across growth, reuse and disposal of their storage.</summary>
public sealed class PdfStrokeBufferFuzzTests
{
    /// <summary>A point count beyond the initial allocation for both arrays.</summary>
    private const int Many = 96;

    /// <summary>Bounds and stroke lengths describe exactly the points added since the last clear.</summary>
    [Test]
    public void GrowthAndReusePreservePointsAndLengths() =>
        Gen.Byte.Sample(static offset =>
        {
            var buffer = default(PdfStrokeBuffer);
            try
            {
                if (!buffer.Points.IsEmpty || !buffer.Lengths.IsEmpty || buffer.GetBounds() != default)
                {
                    return false;
                }

                for (var i = 0; i <= Many; i++)
                {
                    buffer.Add(new(i, offset - i));
                    buffer.EndStroke();
                    buffer.EndStroke();
                }

                if (buffer.GetBounds() != new PdfRectangle(0, offset - Many, Many, offset) || buffer.StrokeCount != Many + 1 || buffer.PointCount != buffer.StrokeCount)
                {
                    return false;
                }

                for (var i = 0; i <= Many; i++)
                {
                    if (buffer.Lengths[i] != 1 || buffer.Points[i] != new Vector2(i, offset - i))
                    {
                        return false;
                    }
                }

                buffer.Clear();
                buffer.Add(Vector2.One);
                buffer.EndStroke();
                return buffer.StrokeCount == 1 && buffer.PointCount == 1 && buffer.Lengths[0] == 1 && buffer.Points[0] == Vector2.One;
            }
            finally
            {
                buffer.Dispose();
                buffer.Dispose();
            }
        });
}
