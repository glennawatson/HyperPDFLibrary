// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that vertical origins and advances survive range and list compression.</summary>
public sealed class CidVerticalWidthsFuzzTests
{
    /// <summary>Defaults are omitted only when both standard values apply. Every written exception retains all three metric values.</summary>
    [Test]
    public void WidthVectorsRoundTrip() => Gen.Byte.Sample(static seed =>
    {
        const int count = 32;
        var cids = new int[count];
        var widths = new float[count];
        var advances = new float[count];
        var origins = new float[count];
        for (var i = 0; i < count; i++)
        {
            var slot = i % 0x10;
            cids[i] = i + (i / 0x10) + seed;
            widths[i] = slot < 0x08 ? seed : slot;
            advances[i] = slot switch { < sizeof(uint) => -1, < 0x08 => -slot, _ => CidVerticalWidths.StandardAdvance };
            origins[i] = slot switch { < sizeof(uint) => seed, < 0x08 => slot, _ => CidVerticalWidths.StandardOriginY };
        }

        var metrics = new VerticalMetrics(advances, origins);
        var at = CidVerticalWidths.ChooseDefault(metrics);
        var table = CidMetricsTable.ReadVertical(CidVerticalWidths.Create(null, cids, widths, metrics, at));
        if (CidVerticalWidths.CreateDefault(null, metrics, at) is not null || CidVerticalWidths.CreateDefault(null, metrics, 0) is not { Count: sizeof(ushort) } changed
            || !FuzzInputs.Near(changed.GetSingle(0), seed) || !FuzzInputs.Near(changed.GetSingle(1), -1))
        {
            return false;
        }

        for (var i = 0; i < count; i++)
        {
            if (table.TryGetVertical(cids[i], out var item))
            {
                if (!FuzzInputs.Near(item.Advance, advances[i]) || !FuzzInputs.Near(item.OriginX, widths[i] / sizeof(ushort)) || !FuzzInputs.Near(item.OriginY, origins[i]))
                {
                    return false;
                }
            }
            else if (!FuzzInputs.Near(advances[i], advances[at]) || !FuzzInputs.Near(origins[i], origins[at]))
            {
                return false;
            }
        }

        return CidVerticalWidths.CreateDefault(null, new([seed], [CidVerticalWidths.StandardOriginY]), 0) is { Count: sizeof(ushort) };
    });
}
