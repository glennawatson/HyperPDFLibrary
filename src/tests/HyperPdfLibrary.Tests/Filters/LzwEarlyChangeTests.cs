// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Compression;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Filters;

/// <summary>Tests how LZWDecode reads /EarlyChange (ISO 32000-2 table 8) before handing the data to HyperCodecs.</summary>
public sealed class LzwEarlyChangeTests
{
    /// <summary>The length of the sample, long enough to pass several code-width changes.</summary>
    private const int SampleLength = 9000;

    /// <summary>The seed of the sample.</summary>
    private const uint Seed = 77;

    /// <summary>Verifies that /EarlyChange is 1 unless it is exactly 0, as other readers treat it.</summary>
    /// <param name="value">The /EarlyChange value, or -1 to leave it out.</param>
    /// <param name="expected">The early change used.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1, 1)]
    [Arguments(0, 0)]
    [Arguments(1, 1)]
    [Arguments(7, 1)]
    public async Task EarlyChangeIsOneUnlessZero(int value, int expected)
    {
        var parameters = new PdfDictionary(null);
        if (value >= 0)
        {
            parameters.Add(KnownName.EarlyChange, PdfValue.FromInteger(value));
        }

        await Assert.That(PdfStreamDecoder.EarlyChange(parameters)).IsEqualTo(expected);
        await Assert.That(PdfStreamDecoder.EarlyChange(null)).IsEqualTo(1);
    }

    /// <summary>Verifies that data coded with either early change decodes through the stream decoder when /EarlyChange says so.</summary>
    /// <param name="earlyChange">The early change the data was coded with.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task StreamDecoderUsesTheDeclaredEarlyChange(int earlyChange, CancellationToken cancellationToken)
    {
        var sample = new SampleRandom(Seed).NextBytes(SampleLength);
        var parameters = new PdfDictionary(null);
        parameters.Add(KnownName.EarlyChange, PdfValue.FromInteger(earlyChange));

        await Assert.That(FilterRoundTrip.Decode(KnownName.LZWDecode, parameters, Encode(sample, earlyChange, cancellationToken))).IsEquivalentTo(sample);
    }

    /// <summary>Codes bytes as LZW.</summary>
    /// <param name="sample">The bytes.</param>
    /// <param name="earlyChange">The early change.</param>
    /// <param name="cancellationToken">Cancels the encode.</param>
    /// <returns>The coded bytes.</returns>
    private static byte[] Encode(byte[] sample, int earlyChange, CancellationToken cancellationToken)
    {
        var encoded = default(PooledBuffer);
        try
        {
            PdfLzw.EncodeTo(sample, ref encoded, earlyChange, cancellationToken);
            return encoded.ToArray();
        }
        finally
        {
            encoded.Dispose();
        }
    }
}
