// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that unsupported row layouts leave the decoded samples unchanged.</summary>
public sealed class PredictorFilterFuzzTests
{
    /// <summary>The TIFF horizontal predictor.</summary>
    private const int Tiff = 2;

    /// <summary>PDF does not define three-bit TIFF samples.</summary>
    private const int InvalidDepth = 3;

    /// <summary>Invalid sample widths preserve the bytes passed to the predictor.</summary>
    /// <param name="cancellationToken">Cancels prediction.</param>
    [Test]
    public void InvalidDepthPreservesBytes(CancellationToken cancellationToken) =>
        FuzzInputs.Bytes.Sample(bytes =>
        {
            var parameters = new PdfDictionary(null);
            parameters.Set(KnownName.Predictor, PdfValue.FromInteger(Tiff));
            parameters.Set(KnownName.BitsPerComponent, PdfValue.FromInteger(InvalidDepth));
            var buffer = default(PooledBuffer);
            try
            {
                byte[] expected = [0, .. bytes];
                buffer.Write(expected);
                PredictorFilter.Apply(parameters, ref buffer, cancellationToken);
                return buffer.WrittenSpan.SequenceEqual(expected);
            }
            finally
            {
                buffer.Dispose();
            }
        });
}
