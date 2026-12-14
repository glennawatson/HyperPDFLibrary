// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks DeviceN tints through palette, cached and wide sample conversions.</summary>
public sealed class DeviceNColorSpaceFuzzTests
{
    /// <summary>Repeated as well as distinct pixels use all tint components, including components beyond the cache key.</summary>
    [Test]
    public void InkCountsAndRows() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (a, b, none) =>
    {
        var intent = new IccRendering(IccIntent.Perceptual, false);
        var profile = BlackPointCompensationTests.IccSpace(BlackPointCompensationTests.CmykProfile(), sizeof(uint));
        foreach (var count in new[] { 1, sizeof(ushort), sizeof(uint), sizeof(uint) + 1, PdfColorSpace.MaxComponents })
        {
            var names = Enumerable.Repeat(none ? "None" : "Varnish", count).ToArray();
            var space = new DeviceNColorSpace(count, new(profile, null), none, names);
            var inputs = new float[count];
            space.GetInitialColor(inputs);
            var first = Enumerable.Repeat(a, count).ToArray();
            var second = first.ToArray();
            second[^1] = b;
            var variant = space.ForRendering(intent);
            var state = ColorState.Resolve(space, inputs);
            if (space.Kind != PdfColorSpaceKind.DeviceN || space.Components != count || space.PaintsNothing != none || !space.ColorantNames.SequenceEqual(names)
                || !Array.TrueForAll(inputs, static tint => FuzzInputs.Near(tint, 1)) || !ReferenceEquals(space.Alternate, profile)
                || !ReferenceEquals(space.ForRendering(IccRendering.Default), space) || ReferenceEquals(space, variant) || !ReferenceEquals(space.ForRendering(intent), variant)
                || !PdfColorSpaceFuzzTests.RowMatches(variant, [.. first, .. first, .. second, .. first]) || state.Rerender(IccRendering.Default, intent) != state)
            {
                return false;
            }
        }

        return true;
    });
}
