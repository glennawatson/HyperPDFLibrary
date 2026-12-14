// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Signing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the hash index and ordered reference list used for each type of validation data.</summary>
public sealed class PdfStoredKindFuzzTests
{
    /// <summary>The bound is larger than the first pooled block.</summary>
    private const int MaxItems = 40;

    /// <summary>Growing the hash table preserves the first reference for every digest, while the reference list preserves insertion order.</summary>
    [Test]
    public void DuplicateDataRetainsFirstReference() =>
        Gen.Byte.Array[0, MaxItems].Sample(static values =>
        {
            var stored = default(PdfStoredKind);
            var first = new Dictionary<byte, PdfValue>();
            try
            {
                for (var i = 0; i < values.Length; i++)
                {
                    var reference = PdfValue.FromReference(new(i + 1, 0));
                    var digest = SHA256.HashData([values[i]]);
                    stored.AddReference(reference);
                    stored.AddHash(digest, reference);
                    stored.AddHash(digest, default);
                    _ = first.TryAdd(values[i], reference);
                }

                for (var i = 0; i < values.Length; i++)
                {
                    var hash = SHA256.HashData([values[i]]);
                    if (!stored.TryGetHash(hash, out var found) || found.AsReference() != first[values[i]].AsReference() || stored.References[i].AsReference().Number != i + 1)
                    {
                        return false;
                    }
                }

                stored.Release();
                return stored.References.IsEmpty && !stored.TryGetHash(SHA256.HashData([0]), out _);
            }
            finally
            {
                stored.Release();
            }
        });
}
