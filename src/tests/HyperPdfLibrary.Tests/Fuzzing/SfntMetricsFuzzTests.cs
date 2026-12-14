// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks advances and side bearings when the last advance applies to multiple glyphs.</summary>
public sealed class SfntMetricsFuzzTests
{
    /// <summary>After the last long metric only the advance repeats; each glyph keeps its own signed bearing.</summary>
    [Test]
    public void TrailingMetricsReuseOnlyTheAdvance() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (first, second) =>
    {
        var raw = new byte[sizeof(uint) + sizeof(ushort)];
        BinaryPrimitives.WriteUInt16BigEndian(raw, first);
        BinaryPrimitives.WriteInt16BigEndian(raw.AsSpan(sizeof(ushort)), (short)-first);
        BinaryPrimitives.WriteInt16BigEndian(raw.AsSpan(sizeof(uint)), second);
        return SfntMetrics.Advance(raw, 0, first) == 0 && SfntMetrics.Advance(raw, 1, 0) == first && SfntMetrics.Advance(raw, 1, 1) == first
            && SfntMetrics.Bearing(raw, 1, 0) == -first && SfntMetrics.Bearing(raw, 1, 1) == second;
    });
}
