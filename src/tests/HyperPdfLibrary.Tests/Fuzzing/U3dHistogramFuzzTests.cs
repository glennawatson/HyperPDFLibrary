// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Media.U3d;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the cumulative counts used by the arithmetic decoder before and after rescaling.</summary>
public sealed class U3dHistogramFuzzTests
{
    /// <summary>The rescale threshold from the U3D arithmetic coding model.</summary>
    private const int Threshold = 0x1FFF;

    /// <summary>The number of generated long sequences.</summary>
    private const int Samples = 16;

    /// <summary>Every counted symbol owns exactly its interval; unsupported symbols do not change the distribution.</summary>
    [Test]
    public void RetainsFrequencyIntervalsAcrossRescaling() =>
        Gen.Byte.Sample(
            static value =>
            {
                var symbol = (uint)value + 1;
                var histogram = new U3dHistogram();
                histogram.Add(uint.MaxValue);
                for (var i = 0; i < Threshold; i++)
                {
                    histogram.Add(symbol);
                }

                var expected = ((Threshold - 1) >> 1) + 1;
                return histogram.CountOf(symbol) == expected && histogram.CountOf(0) == 1 && histogram.CountBelow(symbol) == 1
                    && histogram.CountOf(uint.MaxValue) == 0 && histogram.CountBelow(uint.MaxValue) == expected + 1
                    && histogram.SymbolAt(0) == 0 && histogram.SymbolAt(1) == symbol && histogram.SymbolAt(histogram.Total - 1) == symbol
                    && histogram.SymbolAt(histogram.Total + 1) == 0;
            },
            iter: Samples);
}
