// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Barcodes;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the pooled list used to assemble the symbols in a Code 128 barcode.</summary>
public sealed class Code128ValuesFuzzTests
{
    /// <summary>A released list is empty and it can be released twice without returning the same buffer twice.</summary>
    [Test]
    public void ReleaseClearsValues() =>
        Gen.Int.Array.Sample(static input =>
        {
            var values = Code128Values.Create(input.Length);
            foreach (var value in input)
            {
                values.Add(value);
            }

            var equal = values.Span.SequenceEqual(input);
            values.Release();
            values.Release();
            return equal && values.Count == 0 && values.Span.IsEmpty;
        });
}
