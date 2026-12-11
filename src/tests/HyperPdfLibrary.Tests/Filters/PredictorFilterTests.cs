// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Filters;

/// <summary>Tests bounded row layouts and cancellation during predictor decoding.</summary>
public sealed class PredictorFilterTests
{
    /// <summary>The TIFF horizontal predictor.</summary>
    private const int Tiff = 2;

    /// <summary>The PNG predictor family.</summary>
    private const int Png = 12;

    /// <summary>The component depth of the ordinary byte layout.</summary>
    private const int ByteBits = 8;

    /// <summary>The samples in a PNG row of the tagged-row cases.</summary>
    private const int PngColumns = 2;

    /// <summary>The bytes retained when a damaged row layout is ignored.</summary>
    private static readonly byte[] Original = [1, 1, 1];

    /// <summary>A two-sample PNG row tagged Sub, then its samples.</summary>
    private static readonly byte[] SubDecoded = [1, 2];

    /// <summary>A two-sample PNG row with the undefined filter tag 5.</summary>
    private static readonly byte[] UnknownTagRow = [5, 7, 8];

    /// <summary>The samples of <see cref="UnknownTagRow"/>, copied as they are.</summary>
    private static readonly byte[] UnknownTagDecoded = [7, 8];

    /// <summary>The running sums of <see cref="Original"/> under the TIFF predictor.</summary>
    private static readonly byte[] TiffDecoded = [1, 2, 3];

    /// <summary>Damaged row dimensions pass through without arithmetic or slicing failures.</summary>
    /// <param name="predictor">The row predictor.</param>
    /// <param name="colors">The declared color components.</param>
    /// <param name="bits">The declared component width.</param>
    /// <param name="columns">The declared row width.</param>
    /// <param name="cancellationToken">Cancels this test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(Png, 1, ByteBits, int.MaxValue)]
    [Arguments(Png, 1, ByteBits, -1)]
    [Arguments(Tiff, -1, ByteBits, -1)]
    [Arguments(Tiff, 1, int.MaxValue, 1)]
    [Arguments(Tiff, 1, -1, 1)]
    public async Task ApplyInvalidLayoutKeepsBytes(int predictor, int colors, int bits, int columns, CancellationToken cancellationToken)
    {
        var parameters = Parameters(predictor, colors, bits, columns);
        await Assert.That(Decode(parameters, Original, cancellationToken)).IsEquivalentTo(Original);
    }

    /// <summary>A cancelled operation stops before changing the decoded rows.</summary>
    /// <param name="predictor">The row predictor.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(Tiff)]
    [Arguments(Png)]
    public async Task ApplyCancelledThrows(int predictor)
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var parameters = Parameters(predictor, 1, ByteBits, 1);
        await Assert.That(() => Decode(parameters, Original, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Verifies that /Predictor values that name no predictor leave the data as it is.</summary>
    /// <param name="predictor">The /Predictor value.</param>
    /// <param name="cancellationToken">Cancels this test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(3)]
    [Arguments(9)]
    public async Task ValuesWithoutAPredictorPassThrough(int predictor, CancellationToken cancellationToken)
    {
        var parameters = Parameters(predictor, 1, ByteBits, 1);
        await Assert.That(Decode(parameters, Original, cancellationToken)).IsEquivalentTo(Original);
    }

    /// <summary>Verifies that every PNG /Predictor value reads each row's own filter tag, here Sub.</summary>
    /// <param name="predictor">The /Predictor value.</param>
    /// <param name="cancellationToken">Cancels this test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(10)]
    [Arguments(Png)]
    [Arguments(15)]
    public async Task EveryPngValueReadsTheRowTag(int predictor, CancellationToken cancellationToken)
    {
        var parameters = Parameters(predictor, 1, ByteBits, PngColumns);
        await Assert.That(Decode(parameters, Original, cancellationToken)).IsEquivalentTo(SubDecoded);
    }

    /// <summary>Verifies that a row whose PNG filter tag the standard does not define is copied as it is.</summary>
    /// <param name="cancellationToken">Cancels this test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task UnknownPngTagCopiesTheRow(CancellationToken cancellationToken)
    {
        var parameters = Parameters(Png, 1, ByteBits, PngColumns);
        await Assert.That(Decode(parameters, UnknownTagRow, cancellationToken)).IsEquivalentTo(UnknownTagDecoded);
    }

    /// <summary>Verifies that the TIFF predictor adds each sample to the one before it in the row.</summary>
    /// <param name="cancellationToken">Cancels this test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task TiffPredictorAddsTheLeftSample(CancellationToken cancellationToken)
    {
        var parameters = Parameters(Tiff, 1, ByteBits, Original.Length);
        await Assert.That(Decode(parameters, Original, cancellationToken)).IsEquivalentTo(TiffDecoded);
    }

    /// <summary>Constructs predictor dimensions without parsing test text.</summary>
    /// <param name="predictor">The predictor.</param>
    /// <param name="colors">The color components.</param>
    /// <param name="bits">The component width.</param>
    /// <param name="columns">The row width.</param>
    /// <returns>The decode parameters.</returns>
    private static PdfDictionary Parameters(int predictor, int colors, int bits, int columns)
    {
        var parameters = new PdfDictionary(null);
        parameters.Add(KnownName.Predictor, PdfValue.FromInteger(predictor));
        parameters.Add(KnownName.Colors, PdfValue.FromInteger(colors));
        parameters.Add(KnownName.BitsPerComponent, PdfValue.FromInteger(bits));
        parameters.Add(KnownName.Columns, PdfValue.FromInteger(columns));
        return parameters;
    }

    /// <summary>Decodes a small row while returning rented output on every exit.</summary>
    /// <param name="parameters">The row layout.</param>
    /// <param name="data">The predicted bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded bytes.</returns>
    private static byte[] Decode(PdfDictionary parameters, byte[] data, CancellationToken cancellationToken)
    {
        var output = default(PooledBuffer);
        try
        {
            output.Write(data);
            PredictorFilter.Apply(parameters, ref output, cancellationToken);
            return output.ToArray();
        }
        finally
        {
            output.Dispose();
        }
    }
}
