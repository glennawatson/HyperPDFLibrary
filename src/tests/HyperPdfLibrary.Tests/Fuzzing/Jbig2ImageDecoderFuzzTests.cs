// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Graphics;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks JBIG2 sample polarity and reduction against the independently decoded packed rows.</summary>
public sealed class Jbig2ImageDecoderFuzzTests
{
    /// <summary>Colour keys retain full resolution. An explicit decode range is applied before converting to compact grayscale.</summary>
    /// <param name="cancellationToken">Cancels bilevel decoding.</param>
    [Test]
    public void ColourKeysPreventReduction(CancellationToken cancellationToken) => Gen.Byte.Sample(seed =>
    {
        var sample = Jbig2Samples.TextArith;
        var header = new ImageHeader(sample.Width, sample.Height, 1, false, false, PdfColorSpace.DeviceGray, null, [seed & 1, seed & 1]);
        var pools = new ScratchPools();
        try
        {
            var parameters = new PdfDictionary(null);
            var original = Jbig2ImageDecoder.Decode(header, sample.Data, parameters, 0, pools, cancellationToken);
            var reduced = Jbig2ImageDecoder.Decode(header, sample.Data, parameters, 1, pools, cancellationToken);
            if (reduced.Width != sample.Width || !original.Pixels.SequenceEqual(reduced.Pixels))
            {
                return false;
            }

            foreach (var decode in new float[][] { [0, 1], [0, 0], [1, 1] })
            {
                header = header with { Decode = decode, ColorKey = null, Compact = true };
                var compact = Jbig2ImageDecoder.Decode(header, sample.Data, parameters, 1, pools, cancellationToken);
                var full = Jbig2ImageDecoder.Decode(header with { Compact = false }, sample.Data, parameters, 1, pools, cancellationToken);
                if (compact.Width != full.Width || (compact.IsGray && !compact.Pixels.SequenceEqual(full.Pixels.Where(static (_, index) => index % sizeof(uint) == 0))))
                {
                    return false;
                }
            }

            return true;
        }
        finally
        {
            pools.Close();
        }
    });

    /// <summary>Gray, stencil and compact requests use the requested polarity for the same source pixels.</summary>
    /// <param name="cancellationToken">Cancels image decoding.</param>
    [Test]
    public void ReducedRowsMatchPackedSamples(CancellationToken cancellationToken) => Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample((seed, mask, invert) =>
    {
        var samples = new[] { Jbig2Samples.TextArith, Jbig2Samples.HalftoneArith, Jbig2Samples.GenericMmr, Jbig2Samples.SymbolsGlobalsRefinementAggregate };
        var sample = samples[seed % samples.Length];
        var stream = Jbig2ImageDecoderTests.Image(sample, mask, invert);
        var rows = Jbig2ImageDecoderTests.Rows(sample, cancellationToken);
        var compact = PdfImageDecoder.DecodeCompact(stream, 1, cancellationToken);
        var full = PdfImageDecoder.Decode(stream, null, cancellationToken);
        var reduced = Jbig2ImageDecoderTests.DecodeReduced(stream, cancellationToken);
        if (compact is null || full is null || compact.IsStencilMask != mask || compact.IsGray == mask
            || !Jbig2ImageDecoderTests.ReducedMatches(reduced, rows, sample, mask ? 1 : sizeof(uint), mask ? !invert : invert)
            || !Jbig2ImageDecoderTests.ReducedMatches(compact, rows, sample, 1, mask ? !invert : invert))
        {
            return false;
        }

        const int bits = 8;
        var x = seed % full.Width;
        var y = seed % full.Height;
        var white = ((rows[(y * ((full.Width + bits - 1) / bits)) + (x / bits)] >> (bits - 1 - (x % bits))) & 1) != 0;
        return full.Width == sample.Width && full.Height == sample.Height
            && full.Pixels[((y * full.Width) + x) * (mask ? 1 : sizeof(uint))] == ((white ^ invert ^ mask) ? byte.MaxValue : 0);
    });
}
