// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Images;
using HyperPdfLibrary.Filters;

namespace HyperPdfLibrary.Tests.Filters;

/// <summary>Applies a PDF row predictor with HyperCodecs, so filter tests can build predicted streams for the PDF decoder to undo.</summary>
internal static class PredictorTestEncoding
{
    /// <summary>Predicts samples into a buffer.</summary>
    /// <param name="samples">The samples, whole rows.</param>
    /// <param name="predictor">The PDF /Predictor value: 2 for TIFF, 10 to 15 for PNG.</param>
    /// <param name="columns">The /Columns value.</param>
    /// <param name="colors">The /Colors value.</param>
    /// <param name="bits">The /BitsPerComponent value.</param>
    /// <param name="output">Receives the predicted bytes.</param>
    internal static void Encode(ReadOnlySpan<byte> samples, int predictor, int columns, int colors, int bits, ref PooledBuffer output)
    {
        var options = new PdfPredictorOptions((PdfImagePredictor)predictor, columns, colors, bits);
        var length = PdfPredictorRows.GetEncodedLength(samples.Length, options);
        output.Advance(PdfPredictorRows.Encode(samples, output.GetSpan(length), options, CancellationToken.None));
    }
}
