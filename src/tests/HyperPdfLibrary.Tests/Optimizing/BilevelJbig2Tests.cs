// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;

namespace HyperPdfLibrary.Tests.Optimizing;

/// <summary>Checks the optimiser's JBIG2 choice: early rejection, detached bytes, and streams the PDF decoder reads back.</summary>
public sealed class BilevelJbig2Tests
{
    /// <summary>The synthetic page width.</summary>
    private const int Width = 64;

    /// <summary>The synthetic page height.</summary>
    private const int Height = 2;

    /// <summary>The bits in a packed byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The side of the text page.</summary>
    private const int TextSide = 96;

    /// <summary>The seed of the text page.</summary>
    private const int TextSeed = 7;

    /// <summary>Verifies that a coding cannot beat a non-positive byte limit, so none is made.</summary>
    /// <param name="limit">The byte limit.</param>
    /// <param name="cancellationToken">Cancels the selection.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0L)]
    [Arguments(-1L)]
    public async Task NonPositiveLimitSkipsEncoding(long limit, CancellationToken cancellationToken)
    {
        _ = BilevelJbig2.Choose(ReadOnlyMemory<byte>.Empty, Width, Height, PdfJbig2Mode.Lossless, limit, cancellationToken);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = BilevelJbig2.Choose(ReadOnlyMemory<byte>.Empty, Width, Height, PdfJbig2Mode.Lossless, limit, cancellationToken);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(result).IsNull();
        await Assert.That(allocated).IsEqualTo(0);
    }

    /// <summary>Verifies that an early byte-limit rejection cannot bypass cancellation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CancelledZeroLimitStillThrows()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(() => BilevelJbig2.Choose(ReadOnlyMemory<byte>.Empty, Width, Height, PdfJbig2Mode.Lossless, 0, source.Token))
            .Throws<OperationCanceledException>();
    }

    /// <summary>Verifies that a returned coding owns its bytes independently of the next call.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WinningBytesRemainDetached(CancellationToken cancellationToken)
    {
        var rows = new byte[Width * Height / ByteBits];
        var first = BilevelJbig2.Choose(rows, Width, Height, PdfJbig2Mode.Lossless, long.MaxValue, cancellationToken)!;
        var expected = first.Data.ToArray();
        rows.AsSpan().Fill(byte.MaxValue);
        var second = BilevelJbig2.Choose(rows, Width, Height, PdfJbig2Mode.Lossless, long.MaxValue, cancellationToken)!;

        await Assert.That(first.Data).IsEquivalentTo(expected);
        await Assert.That(second.Data).IsNotSameReferenceAs(first.Data);
        await Assert.That(first.IsLossless).IsTrue();
        await Assert.That(second.IsLossless).IsTrue();
    }

    /// <summary>
    /// Verifies that a lossless coding of a text page, whose symbol segments are joined in front of the page segments,
    /// decodes through the PDF image decoder to the rows it was given.
    /// </summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task JoinedLosslessStreamDecodesToTheSameRows(CancellationToken cancellationToken)
    {
        var size = new HyperCodecs.Images.ImageSize(TextSide, TextSide);
        var rows = BilevelTestPages.Text(size, new(1, TextSeed, 0));
        var coding = BilevelJbig2.Choose(rows, TextSide, TextSide, PdfJbig2Mode.Lossless, long.MaxValue, cancellationToken)!;

        var fromJbig2 = PdfImageDecoder.Decode(CodecTestImages.Image(KnownName.JBIG2Decode, size, 1, KnownName.DeviceGray, coding.Data));
        var fromRows = PdfImageDecoder.Decode(CodecTestImages.Image(null, size, 1, KnownName.DeviceGray, rows));

        await Assert.That(coding.IsLossless).IsTrue();
        await Assert.That(fromJbig2).IsNotNull();
        await Assert.That(fromJbig2!.Pixels).IsEquivalentTo(fromRows!.Pixels);
    }
}
