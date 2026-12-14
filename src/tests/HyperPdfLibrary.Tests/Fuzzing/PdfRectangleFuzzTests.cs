// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF rectangle conversion and geometry against the input corners.</summary>
public sealed class PdfRectangleFuzzTests
{
    /// <summary>Array conversion preserves all corners and overlap with a translated rectangle has the expected width.</summary>
    [Test]
    public void OverlapAndUnionRespectCoordinates() =>
        Gen.Select(Gen.Short, Gen.Short, Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (x, y, width, height, shift) =>
        {
            var rectangle = PdfRectangle.FromCorners(x + width, y + height, x, y);
            var other = new PdfRectangle(x + shift, y, x + shift + width, y + height);
            var overlap = rectangle.Intersect(other);
            var bounds = rectangle.Union(other);
            return rectangle == new PdfRectangle(x, y, x + width, y + height)
                && PdfRectangle.TryFromArray(rectangle.ToArray(null), out var copy) && copy == rectangle
                && !PdfRectangle.TryFromArray(null, out _) && !PdfRectangle.TryFromArray(new(null, []), out _)
                && MathF.Abs(bounds.Width - (width + shift)) <= float.Epsilon && MathF.Abs(bounds.Height - height) <= float.Epsilon
                && MathF.Abs(overlap.Height - height) <= float.Epsilon && MathF.Abs(overlap.Width - (width - shift)) <= float.Epsilon
                && overlap.IsEmpty == (shift >= width || height == 0);
        });
}
