// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the document byte key comparer's owned keys and span lookups agree on equality and hash codes.</summary>
public sealed class DocumentByteArrayComparerFuzzTests
{
    /// <summary>Null is equal to itself but not to an empty key, and an owned key copies its input.</summary>
    [Test]
    public void EqualityIsReflexiveAndBasedOnBytes() =>
        Gen.Select(FuzzInputs.Bytes, FuzzInputs.Bytes).Sample(static (left, right) =>
        {
            var comparer = ByteArrayComparer.Instance;
            var copied = comparer.Create(left);
            var same = left.AsSpan().SequenceEqual(right);
            return comparer.Equals((byte[]?)null, null) && !comparer.Equals(left, null) && !comparer.Equals((byte[]?)null, left)
                && comparer.Equals(copied, left) && comparer.Equals(left.AsSpan(), right) == same && comparer.Equals(left, right) == same
                && comparer.GetHashCode(left.AsSpan()) == comparer.GetHashCode(copied) && (left.Length == 0 || !ReferenceEquals(left, copied));
        });
}
