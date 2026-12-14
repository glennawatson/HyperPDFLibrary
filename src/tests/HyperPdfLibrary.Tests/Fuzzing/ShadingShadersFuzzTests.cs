// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics.Shadings;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.Render.Managed.Images;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the gradient stops, image matrices and field validation of PDF shadings.</summary>
public sealed class ShadingShadersFuzzTests
{
    /// <summary>Gradient endpoints independently extend or become transparent.</summary>
    [Test]
    public void GradientStopsReflectExtension() => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (sample, before, after) =>
    {
        using var store = StoreOpening.OpenWith(TestPdf.Create(1), ManagedTestRegistration.CreateServices().PasswordlessOpenOptions);
        foreach (var kind in new[] { PdfShadingKind.Axial, PdfShadingKind.Radial })
        {
            var dict = MeshBuilderFuzzTests.Dictionary(store, kind);
            var coords = kind == PdfShadingKind.Axial ? new float[] { 0, 0, sample + 1, 1 } : [0, 0, 1, sample + 1, 1, sample + 1];
            dict.Set(KnownName.Coords, FixTestHelpers.Numbers(coords));
            if (Shader(dict) is not null)
            {
                return false;
            }

            var function = FixTestHelpers.Dictionary(KnownName.FunctionType, PdfValue.FromInteger(sizeof(ushort)));
            function.Add(KnownName.Domain, FixTestHelpers.Numbers(0, 1));
            function.Add(KnownName.N, PdfValue.FromInteger(1));
            dict.Set(KnownName.Function, PdfValue.FromDictionary(function));
            dict.Set(KnownName.Extend, FixTestHelpers.Array(PdfValue.FromBoolean(before), PdfValue.FromBoolean(after)));
            dict.Set(KnownName.Domain, FixTestHelpers.Numbers(0, 1));
            if (Shader(dict) is not { } shader || shader.Colors.Length != ShadingShaders.GradientSamples + (before ? 0 : 1) + (after ? 0 : 1)
                || shader.Colors[0].Alpha != (before ? byte.MaxValue : 0) || shader.Colors[^1].Alpha != (after ? byte.MaxValue : 0)
                || shader.Colors[before ? 0 : 1] != PdfColor.Black || shader.Colors[ShadingShaders.GradientSamples - (before ? 1 : 0)] != PdfColor.White
                || shader.Start != new PdfPoint(0, 0) || shader.End != new PdfPoint(sample + 1, 1))
            {
                return false;
            }

            dict.Set(KnownName.Coords, FixTestHelpers.Numbers(0, 0));
            if (Shader(dict) is not null)
            {
                return false;
            }

            dict.Set(KnownName.Coords, default);
            if (Shader(dict) is not null)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Function shadings rasterise exactly two variables into an image over the declared domain.</summary>
    [Test]
    public void FunctionImagesUseTheDomain() => Gen.Byte.Sample(FunctionImage, iter: 1);

    /// <summary>Checks the function shader's centre value and the placement of its raster.</summary>
    /// <param name="shift">The offset to apply to the raster.</param>
    /// <returns>Whether the pixel and matrix match the function's domain.</returns>
    private static bool FunctionImage(byte shift)
    {
        using var store = StoreOpening.OpenWith(TestPdf.Create(1), ManagedTestRegistration.CreateServices().PasswordlessOpenOptions);
        var dict = MeshBuilderFuzzTests.Dictionary(store, PdfShadingKind.FunctionBased);
        var function = FixTestHelpers.Dictionary(KnownName.FunctionType, PdfValue.FromInteger(sizeof(uint)));
        function.Add(KnownName.Domain, FixTestHelpers.Numbers(0, 1, 0, 1));
        function.Add(KnownName.Range, FixTestHelpers.Numbers(0, 1));
        dict.Add(KnownName.Function, PdfValue.FromStream(new(function, "{ pop }"u8.ToArray())));
        var inherited = Shader(dict);
        if (inherited is not { Image: ManagedRenderImage image, Mode: PdfShaderTileMode.Decal, Linear: true } || image.Width != image.Height
            || image.Read(0, 0) != 0xFF000000U || image.Read(image.Width - 1, 0) != uint.MaxValue)
        {
            return false;
        }

        dict.Set(KnownName.Domain, FixTestHelpers.Numbers(0, 1, 0, 1));
        dict.Set(KnownName.Matrix, FixTestHelpers.Numbers(1, 0, 0, 1, shift, -shift));
        var moved = Shader(dict);
        if (moved?.ImageMatrix != inherited.ImageMatrix * Matrix3x2.CreateTranslation(shift, -shift))
        {
            return false;
        }

        function.Set(KnownName.Domain, FixTestHelpers.Numbers(0, 1, 0, 1, 0, 1));
        dict.Set(KnownName.Function, PdfValue.FromStream(new(function, "{ pop pop }"u8.ToArray())));
        return Shader(dict) is null;
    }

    /// <summary>Builds the managed shader from a dictionary.</summary>
    /// <param name="dict">The shading dictionary.</param>
    /// <returns>The shader when the parameters are valid.</returns>
    private static ManagedRenderShader? Shader(PdfDictionary dict) => PdfShading.Parse(PdfValue.FromDictionary(dict), null)?.GetShader() as ManagedRenderShader;
}
