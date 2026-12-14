// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;
using HyperPdfLibrary.Tests.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF bit order, row padding and the pixel identity of lossless bilevel encodings.</summary>
public sealed class BilevelEncoderFuzzTests
{
    /// <summary>The first level on the white side of the black and white threshold.</summary>
    private const byte Threshold = 128;

    /// <summary>The largest width for checking row padding and complete vector steps.</summary>
    private const int MaxWidth = 80;

    /// <summary>Scalar and vector paths produce the reference packed row and the same thresholded samples.</summary>
    [Test]
    public void PackedRowsKeepBitOrderAndClearPadding() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Int[1, MaxWidth], Gen.Bool).Sample(static (bytes, width, accelerated) =>
        {
            var height = bytes.Length / width;
            var thresholded = bytes.Select(static x => x >= Threshold ? byte.MaxValue : (byte)0).ToArray();
            var expected = OptimizerSamples.Pack(thresholded, width, height);
            var stride = BilevelTestPages.RowBytes(width);
            var row = new byte[stride];
            var samples = new byte[width];
            var packed = default(PooledBuffer);
            var unpacked = default(PooledBuffer);
            try
            {
                BilevelEncoder.Pack(bytes, width, height, ref packed);
                BilevelEncoder.Unpack(packed.WrittenSpan, width, height, ref unpacked);
                for (var y = 0; y < height; y++)
                {
                    row.AsSpan().Clear();
                    BilevelEncoder.PackRow(bytes.AsSpan(y * width, width), row, accelerated);
                    BilevelEncoder.UnpackRow(row, samples, accelerated);
                    if (!row.AsSpan().SequenceEqual(expected.AsSpan(y * stride, stride)) || !samples.AsSpan().SequenceEqual(thresholded.AsSpan(y * width, width)))
                    {
                        return false;
                    }
                }

                return expected.AsSpan().SequenceEqual(packed.WrittenSpan) && unpacked.WrittenSpan.SequenceEqual(thresholded.AsSpan(0, height * width))
                    && BilevelEncoder.IsBlackAndWhite(bytes) == Array.TrueForAll(bytes, static b => b is 0 or byte.MaxValue);
            }
            finally
            {
                packed.Dispose();
                unpacked.Dispose();
            }
        });

    /// <summary>A winning lossless encoding is strictly smaller than the budget and decodes to the same visible samples.</summary>
    /// <param name="cancellationToken">Cancels image encoding.</param>
    [Test]
    public void LosslessCodingKeepsPixelsAndHonorsTheByteBudget(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaxWidth], Gen.Byte, Gen.Bool, Gen.Bool).Sample((width, seed, fax, jbig2) =>
        {
            var size = new HyperCodecs.Images.ImageSize(width, width);
            var rows = BilevelTestPages.Text(size, new(1, seed, 0));
            var raw = CodecTestImages.Image(null, size, 1, KnownName.DeviceGray, rows);
            var pools = new ScratchPools();
            try
            {
                var codings = new BilevelCodings(fax, jbig2 ? PdfJbig2Mode.Lossless : PdfJbig2Mode.Off);
                var pixelSize = new PixelSize(width, width, 1);
                if (BilevelEncoder.Encode(raw.Dictionary, rows, pixelSize, long.MaxValue, codings, pools, cancellationToken) is not { } result)
                {
                    return false;
                }

                var rejected = BilevelEncoder.Encode(raw.Dictionary, rows, pixelSize, result.Stream.RawLength, codings, pools, cancellationToken);
                var before = PdfImageDecoder.Decode(raw);
                var after = PdfImageDecoder.Decode(result.Stream);
                return result.IsLossless && rejected is null && codings.IsAnyEnabled == (fax || jbig2) && before is not null && after is not null
                    && before.Pixels.AsSpan().SequenceEqual(after.Pixels) && !raw.Dictionary.ContainsKey(KnownName.Filter);
            }
            finally
            {
                pools.Close();
            }
        });
}
