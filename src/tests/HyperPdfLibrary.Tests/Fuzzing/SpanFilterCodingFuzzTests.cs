// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Filters;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how a codec's decoded size is passed to a bounded destination.</summary>
public sealed class SpanFilterCodingFuzzTests
{
    /// <summary>An unrepresentable size saturates the estimate without requiring a multi-gigabyte output.</summary>
    [Test]
    public void SizeEstimateSaturates() =>
        FuzzInputs.Bytes.Sample(static bytes =>
            SpanFilterCoding.DecodedLength(bytes, static (data, _) => data.Length, CancellationToken.None) == bytes.Length
            && SpanFilterCoding.DecodedLength(bytes, static (_, _) => throw new InvalidDataException(), CancellationToken.None) == int.MaxValue);
}
