// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Graphics.Shadings;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Render.Managed;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks shading metadata, immutable colour variants and sampled mesh ramp coordinates.</summary>
public sealed class PdfShadingFuzzTests
{
    /// <summary>The offset from a texel edge to its centre.</summary>
    private const float TexelCentre = 0.5F;

    /// <summary>A shading changes to the same ICC variant as its colour space, keeping its cached rendering and all shading parameters.</summary>
    [Test]
    public void ShadingRetainsRequestedIccVariant() => Gen.Byte.Sample(static ink =>
    {
        var dict = MeshBuilderFuzzTests.Dictionary(null, PdfShadingKind.Axial);
        var profile = new PdfStream(FixTestHelpers.Dictionary(KnownName.N, PdfValue.FromInteger(sizeof(uint))), BlackPointCompensationTests.CmykProfile());
        dict.Set(KnownName.ColorSpace, FixTestHelpers.Array(FixTestHelpers.Name(KnownName.ICCBased), PdfValue.FromStream(profile)));
        var original = PdfShading.Parse(PdfValue.FromDictionary(dict), null)!;
        var rendering = new IccRendering(IccIntent.Perceptual, false);
        var variant = original.ForRendering(rendering);
        var expected = original.ColorSpace.ForRendering(rendering);
        var actual = new byte[sizeof(uint)];
        var reference = new byte[sizeof(uint)];
        byte[] tints = [ink, 0, 1, 0];
        expected.ConvertRow(tints, reference, 1);
        variant.ColorSpace.ConvertRow(tints, actual, 1);
        return ReferenceEquals(expected, variant.ColorSpace) && ReferenceEquals(variant, original.ForRendering(rendering))
            && ReferenceEquals(original.Dictionary, variant.Dictionary) && variant.Kind == original.Kind && actual.SequenceEqual(reference);
    });

    /// <summary>Valid bounds and background colours are retained. Invalid shading types or backgrounds are not used.</summary>
    [Test]
    public void ShadingMetadataAndTransfer() => Gen.Byte.Sample(static seed =>
    {
        var dict = MeshBuilderFuzzTests.Dictionary(null, PdfShadingKind.Axial);
        var box = FixTestHelpers.Numbers(0, 0, seed + 1, seed + 1);
        dict.Add(KnownName.BBox, box);
        dict.Add(KnownName.AntiAlias, PdfValue.FromBoolean(true));
        dict.Add(KnownName.Background, FixTestHelpers.Numbers(1));
        var value = PdfValue.FromDictionary(dict);
        var shading = PdfShading.Parse(value, null);
        var transfer = new PdfTransfer(new byte[PdfTransfer.Entries * PdfTransfer.Channels]);
        if (shading is not { AntiAlias: true, IsMesh: false, Stream: null, Function: null, Background: 0xFFFFFF } || shading.BBox is not { } area
            || !FuzzInputs.Near(area.Top, seed + 1) || !ReferenceEquals(shading.Dictionary, dict) || !ReferenceEquals(shading.ColorSpace, PdfColorSpace.DeviceGray)
            || !ReferenceEquals(shading.ForRendering(IccRendering.Default), shading) || !ReferenceEquals(shading.ForTransfer(null), shading)
            || shading.GetMesh(1) is not null || MeshBuilder.Build(shading, 1) is not null)
        {
            return false;
        }

        var mapped = shading.ForTransfer(transfer);
        if (mapped.Background is not 0 || !ReferenceEquals(mapped, shading.ForTransfer(transfer)) || PdfShading.ToColor(mapped.ColorSpace, [1]) != PdfColor.Black)
        {
            return false;
        }

        dict.Set(KnownName.Background, FixTestHelpers.Array(PdfValue.FromBoolean(false)));
        if (PdfShading.Parse(value, null)?.Background is not null)
        {
            return false;
        }

        dict.Set(KnownName.ShadingType, PdfValue.FromInteger(0));
        var low = PdfShading.Parse(value, null);
        dict.Set(KnownName.ShadingType, PdfValue.FromInteger(byte.MaxValue));
        return low is null && PdfShading.Parse(value, null) is null && PdfShading.Parse(default, null) is null;
    });

    /// <summary>A mesh with a function uses its decoded scalar as a texture coordinate instead of supplying vertex colours.</summary>
    [Test]
    public void VertexRampUsesDecodedCoordinate() => Gen.Byte.Sample(static seed =>
    {
        using var store = StoreOpening.OpenWith(TestPdf.Create(1), ManagedTestRegistration.CreateServices().PasswordlessOpenOptions);
        var dict = MeshBuilderFuzzTests.Dictionary(store, PdfShadingKind.FreeForm);
        var fn = FixTestHelpers.Dictionary(KnownName.FunctionType, PdfValue.FromInteger(sizeof(ushort)));
        fn.Add(KnownName.Domain, FixTestHelpers.Numbers(0, 1));
        fn.Add(KnownName.N, PdfValue.FromInteger(1));
        dict.Add(KnownName.Function, PdfValue.FromDictionary(fn));
        byte[] triangle = [0, 0, 0, seed, 0, 1, 0, seed, 0, 0, 1, seed];
        foreach (var high in new[] { 0, 1 })
        {
            dict.Set(KnownName.Decode, FixTestHelpers.Numbers(0, 1, 0, 1, 0, high));
            var shading = MeshBuilderFuzzTests.Parse(dict, triangle);
            if (shading is not { IsMesh: true, Stream: not null, Function: not null } || ShadingShaders.Create(shading) is not null
                || shading.GetMesh(1) is not { Chunks: [ManagedRenderVertices { Colors: null, Texture: { } texels }], Ramp: ManagedRenderShader shader }
                || shader.Image is null || !shader.Linear || !FuzzInputs.Near(texels[0].X, (high * seed) + TexelCentre))
            {
                return false;
            }
        }

        return true;
    });
}
