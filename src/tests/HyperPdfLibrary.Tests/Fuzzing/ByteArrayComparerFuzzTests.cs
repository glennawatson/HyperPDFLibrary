// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that byte array keys compare by content for both regular and span lookups.</summary>
public sealed class ByteArrayComparerFuzzTests
{
    /// <summary>Keeping a span as an array key preserves equality and hash code without retaining mutable input.</summary>
    [Test]
    public void SpanAndArrayKeysAgree() =>
        FuzzInputs.Bytes.Sample(static bytes =>
        {
            var comparer = ByteArrayComparer.Instance;
            byte[] source = [.. bytes, 0];
            var key = comparer.Create(source);
            var equal = comparer.Equals(source, key) && comparer.Equals(source.AsSpan(), key)
                && comparer.GetHashCode(key) == comparer.GetHashCode(source.AsSpan());
            source[^1] = 1;
            return equal && !comparer.Equals(source, key) && !comparer.Equals(source.AsSpan(), key)
                && comparer.Equals(key, key) && comparer.Equals((byte[]?)null, null)
                && !comparer.Equals(key, null) && !comparer.Equals((byte[]?)null, key);
        });
}
