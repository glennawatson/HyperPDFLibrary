// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks separation names, rendering-specific tables and row results.</summary>
public sealed class SeparationColorSpaceFuzzTests
{
    /// <summary>Changing the alternate rendering retains the tint, colorant name and no-paint flag.</summary>
    [Test]
    public void RenderingRetainsNameAndTint() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (a, none) =>
    {
        var profile = BlackPointCompensationTests.IccSpace(BlackPointCompensationTests.CmykProfile(), sizeof(uint));
        var name = none ? "None" : "Silver";
        var space = new SeparationColorSpace(new(profile, null), none, name);
        var intent = new IccRendering(IccIntent.Perceptual, false);
        var variant = space.ForRendering(intent);
        float[] initial = [-1];
        space.GetInitialColor(initial);
        var colorant = new PdfColorant(name, PdfColorantKind.Spot);
        return space is { Components: 1, Kind: PdfColorSpaceKind.Separation } && space.PaintsNothing == none && colorant.Kind == PdfColorantKind.Spot && colorant.Name == name
            && FuzzInputs.Near(initial[0], 1) && ReferenceEquals(space.Alternate, profile) && ReferenceEquals(space.ForRendering(IccRendering.Default), space)
            && !ReferenceEquals(space, variant) && ReferenceEquals(variant, space.ForRendering(intent)) && variant.ColorantNames is [var actual] && actual == name
            && PdfColorSpaceFuzzTests.RowMatches(variant, [0, a, byte.MaxValue]);
    });
}
