// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks clamping and rounding of floating-point palette indices.</summary>
public sealed class IndexedColorSpaceFuzzTests
{
    /// <summary>Missing palette bytes are zero; an out-of-range index chooses the nearest palette end.</summary>
    [Test]
    public void PaletteBoundsAndDecode() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (first, second, seed) =>
    {
        var space = new IndexedColorSpace(PdfColorSpace.DeviceGray, 1, [first, second]);
        var shortPalette = new IndexedColorSpace(PdfColorSpace.DeviceGray, 1, [first]);
        var row = new byte[sizeof(uint)];
        shortPalette.ConvertRow([1], row, 1);
        if (space.Kind != PdfColorSpaceKind.Indexed || space.Components != 1 || !ReferenceEquals(space.Base, PdfColorSpace.DeviceGray)
            || !ReferenceEquals(space.ForRendering(IccRendering.Default), space) || row[0] != 0 || row[^1] != byte.MaxValue)
        {
            return false;
        }

        var rgb = new float[PdfColorSpace.RgbComponents];
        const float half = 0.5F;
        foreach (var value in new[] { float.NaN, float.NegativeInfinity, -1F, 0F, MathF.BitDecrement(half), half, 1F, seed, float.PositiveInfinity })
        {
            space.ToRgb([value], rgb);
            var gray = value >= half ? second : first;
            if (Array.Exists(rgb, channel => !FuzzInputs.Near(channel, gray / (float)byte.MaxValue)))
            {
                return false;
            }
        }

        return PdfColorSpaceFuzzTests.RowMatches(space, [0, 1, seed]) && space.GetDefaultDecode(-1).SequenceEqual([0F, 1F])
            && space.GetDefaultDecode(byte.MaxValue).SequenceEqual([0F, byte.MaxValue]);
    });
}
