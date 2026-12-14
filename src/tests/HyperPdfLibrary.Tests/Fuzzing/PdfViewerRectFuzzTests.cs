// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the edge order and centres of viewer-coordinate rectangles.</summary>
public sealed class PdfViewerRectFuzzTests
{
    /// <summary>Converting an already displayed rectangle agrees with the identity transform. Translating it preserves the extent and moves the centre.</summary>
    [Test]
    public void TranslationMovesBothEdgesAndTheCentre() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.SByte, Gen.SByte).Sample(static (width, height, x, y) =>
        {
            const float half = 0.5F;
            var rect = PdfViewerRect.FromViewerRectangle(new(x, y, x + width, y + height));
            var transformed = PdfViewerRect.Transform(0, 0, width, height, Matrix3x2.CreateTranslation(x, y));
            return transformed == rect && MathF.Abs(rect.Left - x) < float.Epsilon && MathF.Abs(rect.Top - y) < float.Epsilon
                && MathF.Abs(rect.Right - (x + width)) < float.Epsilon && MathF.Abs(rect.Bottom - (y + height)) < float.Epsilon
                && MathF.Abs(rect.Width - width) < float.Epsilon && MathF.Abs(rect.Height - height) < float.Epsilon
                && MathF.Abs(rect.CenterX - (x + (half * width))) < float.Epsilon && MathF.Abs(rect.CenterY - (y + (half * height))) < float.Epsilon;
        });
}
