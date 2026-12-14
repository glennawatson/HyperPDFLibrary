// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that uncoloured patterns delegate to their base and coloured patterns need no components.</summary>
public sealed class PatternColorSpaceFuzzTests
{
    /// <summary>A coloured pattern emits opaque black without reading samples. An uncoloured pattern uses the base's initial colour and samples.</summary>
    [Test]
    public void BaseSuppliesPatternColour() => Gen.Byte.Array[sizeof(uint)].Sample(static samples =>
    {
        var colored = PatternColorSpace.Colored;
        float[] rgb = [1, 1, 1];
        colored.GetInitialColor(rgb);
        if (!Array.TrueForAll(rgb, static c => FuzzInputs.Near(c, 1)))
        {
            return false;
        }

        colored.ToRgb([], rgb);
        var row = new byte[sizeof(uint)];
        colored.ConvertRow([], row, 1);
        var uncolored = new PatternColorSpace(PdfColorSpace.DeviceCmyk);
        var initial = new float[uncolored.Components];
        uncolored.GetInitialColor(initial);
        return colored is { Underlying: null, Kind: PdfColorSpaceKind.Pattern, Components: 0 } && Array.TrueForAll(rgb, static c => FuzzInputs.Near(c, 0))
            && row is [0, 0, 0, byte.MaxValue] && colored.GetDefaultDecode(1).Length == 0 && FuzzInputs.Near(initial[^1], 1)
            && uncolored.GetDefaultDecode(1).SequenceEqual(PdfColorSpace.DeviceCmyk.GetDefaultDecode(1)) && PdfColorSpaceFuzzTests.RowMatches(uncolored, samples);
    });
}
