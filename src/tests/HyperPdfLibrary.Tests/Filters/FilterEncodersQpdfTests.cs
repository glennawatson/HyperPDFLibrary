// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Filters;

/// <summary>Checks the stream encodings the writer uses against qpdf, an independent reader. Each test skips when qpdf is not installed.</summary>
public sealed class FilterEncodersQpdfTests
{
    /// <summary>The reason a test is skipped.</summary>
    private const string QpdfMissing = "qpdf is not installed.";

    /// <summary>The samples sent to qpdf: edge cases and shapes that fill tables and runs.</summary>
    private static readonly string[] SampleNames = ["empty", "zeros", "noise", "runs", "alphabet3", "text", "short1", "short5", "short300", "run128", "run129"];

    /// <summary>Checks that qpdf decodes the writer's run-length data.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task.</returns>
    [Test]
    public Task RunLength_DecodedByQpdf_GivesOriginal(CancellationToken cancellationToken) =>
        CheckAsync("/Filter /RunLengthDecode", PdfStreamEncoding.RunLength, cancellationToken);

    /// <summary>Checks that qpdf decodes the writer's ASCII base-85 text of Flate data.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task.</returns>
    [Test]
    public Task FlateAscii85_DecodedByQpdf_GivesOriginal(CancellationToken cancellationToken) =>
        CheckAsync("/Filter [/ASCII85Decode /FlateDecode]", PdfStreamEncoding.FlateAscii85, cancellationToken);

    /// <summary>Checks that qpdf decodes the writer's ASCII hexadecimal text of Flate data.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task.</returns>
    [Test]
    public Task FlateAsciiHex_DecodedByQpdf_GivesOriginal(CancellationToken cancellationToken) =>
        CheckAsync("/Filter [/ASCIIHexDecode /FlateDecode]", PdfStreamEncoding.FlateAsciiHex, cancellationToken);

    /// <summary>Checks that qpdf decodes a two-filter chain, as ISO 32000-2 7.4.1 example 2 writes it: base-85 text of LZW data.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task.</returns>
    [Test]
    public Task LzwAscii85_DecodedByQpdf_GivesOriginal(CancellationToken cancellationToken) =>
        CheckAsync("/Filter [/ASCII85Decode /LZWDecode]", PdfStreamEncoding.LzwAscii85, cancellationToken);

    /// <summary>Encodes every sample with an encoding and checks that qpdf decodes it back.</summary>
    /// <param name="filterEntries">The stream dictionary entries naming the filters.</param>
    /// <param name="encoding">The encoding.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>A task that completes when every sample matches, or the test is skipped.</returns>
    private static async Task CheckAsync(string filterEntries, PdfStreamEncoding encoding, CancellationToken cancellationToken)
    {
        foreach (var sample in FilterSamples.All().Where(static s => SampleNames.Contains(s.Name)))
        {
            await CheckOneAsync(filterEntries, Encode(encoding, sample.Data, cancellationToken), sample.Data, sample.Name, cancellationToken);
        }
    }

    /// <summary>Encodes bytes the way the writer does.</summary>
    /// <param name="encoding">The encoding.</param>
    /// <param name="data">The bytes.</param>
    /// <param name="cancellationToken">Cancels the encode.</param>
    /// <returns>The encoded bytes.</returns>
    private static byte[] Encode(PdfStreamEncoding encoding, byte[] data, CancellationToken cancellationToken)
    {
        var output = default(PooledBuffer);
        try
        {
            StreamEncoder.Encode(encoding, data, PdfCompressionLevel.Balanced, ref output, cancellationToken);
            return output.ToArray();
        }
        finally
        {
            output.Dispose();
        }
    }

    /// <summary>Has qpdf decode one stream and compares the result.</summary>
    /// <param name="filterEntries">The stream dictionary entries naming the filters.</param>
    /// <param name="encoded">The encoded data.</param>
    /// <param name="expected">The original data.</param>
    /// <param name="name">What the data is, shown when the check fails.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>A task that completes when the data matches, or the test is skipped.</returns>
    private static async Task CheckOneAsync(string filterEntries, byte[] encoded, byte[] expected, string name, CancellationToken cancellationToken)
    {
        var result = await QpdfStreamDecoder.DecodeAsync(filterEntries, encoded, cancellationToken);
        if (result is null)
        {
            Skip.Test(QpdfMissing);
            return;
        }

        await Assert.That(result.Data).IsEquivalentTo(expected).Because($"{name}: {result.Errors}");
    }
}
