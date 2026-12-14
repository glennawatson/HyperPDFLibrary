// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the widths a CID font writes against the reader's interpretation of its default, ranges and lists.</summary>
public sealed class CidWidthsFuzzTests
{
    /// <summary>Runs, isolated entries and gaps round trip for small and large width tables. A tie favours the standard default.</summary>
    [Test]
    public void WidthsRoundTrip() => Gen.Byte.Sample(static seed =>
    {
        if (!FuzzInputs.Near(CidWidths.ChooseDefault([]), CidWidths.StandardDefault))
        {
            return false;
        }

        foreach (var count in new[] { sizeof(uint), byte.MaxValue + 1, byte.MaxValue + sizeof(uint) })
        {
            var widths = new float[count];
            var cids = new int[count];
            for (var i = 0; i < count; i++)
            {
                cids[i] = i + (i / 0x10) + seed;
                var at = i % 0x10;
                widths[i] = at switch { < sizeof(uint) => seed, < 0x08 => CidWidths.StandardDefault, _ => seed + at };
            }

            var standard = CidWidths.ChooseDefault(widths);
            var maximum = widths.GroupBy(static w => w).Max(static group => group.Count());
            var tied = widths.Count(static w => FuzzInputs.Near(w, CidWidths.StandardDefault)) == maximum;
            if (widths.Count(w => FuzzInputs.Near(w, standard)) != maximum || (tied && !FuzzInputs.Near(standard, CidWidths.StandardDefault)))
            {
                return false;
            }

            var read = CidMetricsTable.ReadWidths(CidWidths.Create(null, cids, widths, standard));
            for (var i = 0; i < count; i++)
            {
                var set = read.TryGetAdvance(cids[i], out var width);
                if (!FuzzInputs.Near(set ? width : standard, widths[i]))
                {
                    return false;
                }
            }
        }

        return true;
    });
}
