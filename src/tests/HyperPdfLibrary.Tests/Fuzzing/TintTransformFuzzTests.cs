// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Graphics.Functions;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks tint-transform arity and the fallback intensity for missing or mismatched functions.</summary>
public sealed class TintTransformFuzzTests
{
    /// <summary>A matching one-input function is evaluated; otherwise the largest clamped tint darkens the pixel.</summary>
    [Test]
    public void TintFunctionRequiresMatchingInputsAndOutputs() => Gen.Select(Gen.SByte, Gen.Byte).Sample(static (a, b) =>
    {
        var f = ExponentialFunction.Parse(FixTestHelpers.Dictionary(KnownName.N, PdfValue.FromInteger(1)), [0, 1], null);
        var valid = TintTransform.Create(PdfColorSpace.DeviceGray, f, 1);
        var rgb = new float[PdfColorSpace.RgbComponents];
        var tint = b / (float)byte.MaxValue;
        valid.ToRgb([tint], rgb);
        if (f is null || !ReferenceEquals(f, valid.Function) || !Array.TrueForAll(rgb, c => FuzzInputs.Near(c, tint)))
        {
            return false;
        }

        TintTransform[] mismatches =
        [
            TintTransform.Create(PdfColorSpace.DeviceGray, f, sizeof(ushort)),
            TintTransform.Create(PdfColorSpace.DeviceRgb, f, 1),
            TintTransform.Create(PdfColorSpace.DeviceGray, null, 1),
        ];
        foreach (var invalid in mismatches)
        {
            invalid.ToRgb([a, tint], rgb);
            var expected = 1 - Math.Max(tint, Math.Clamp((int)a, 0, 1));
            if (invalid.Function is not null || !Array.TrueForAll(rgb, c => FuzzInputs.Near(c, expected)))
            {
                return false;
            }
        }

        return true;
    });
}
