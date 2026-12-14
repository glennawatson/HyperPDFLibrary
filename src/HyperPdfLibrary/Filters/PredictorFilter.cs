// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Images;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Filters;

/// <summary>Reads a filter's <c>/Predictor</c> parameters (ISO 32000-2 table 10) and undoes the PNG or TIFF predictor they name.</summary>
internal static class PredictorFilter
{
    /// <summary>The TIFF predictor.</summary>
    private const int TiffPredictor = 2;

    /// <summary>The first PNG predictor value.</summary>
    private const int PngPredictors = 10;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The largest supported component count.</summary>
    private const int MaxColors = 32;

    /// <summary>Undoes row prediction in place.</summary>
    /// <param name="parms">The stream's predictor parameters.</param>
    /// <param name="data">The decoded bytes, changed in place and shortened to the samples.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Apply(PdfDictionary? parms, ref PooledBuffer data, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var predictor = parms?.GetInt32(KnownName.Predictor, 1) ?? 1;

        // Values 3 to 9 name no predictor: the data passes through unchanged.
        if (predictor is not (TiffPredictor or >= PngPredictors) || data.Length == 0)
        {
            return;
        }

        // Every PNG predictor value decodes the same way: each row's tag names its filter.
        var settings = Required.Value(parms);
        var options = new PdfPredictorOptions(
            predictor == TiffPredictor ? PdfImagePredictor.TiffHorizontal : PdfImagePredictor.PngOptimum,
            settings.GetInt32(KnownName.Columns, 1),
            Math.Min(settings.GetInt32(KnownName.Colors, 1), MaxColors),
            settings.GetInt32(KnownName.BitsPerComponent, ByteBits));
        try
        {
            // A row with a PNG filter byte the standard does not define is copied as it is, as other readers do.
            data.Length = PdfPredictorRows.DecodeAvailable(Required.Value(data.Array).AsSpan(0, data.Length), options, PdfPredictorRecovery.TreatUnknownPngFiltersAsNone, cancellationToken);
        }
        catch (ArgumentException)
        {
            // A layout the predictor cannot use, such as 3 bits per component, leaves the data as it was decoded.
        }
    }
}
