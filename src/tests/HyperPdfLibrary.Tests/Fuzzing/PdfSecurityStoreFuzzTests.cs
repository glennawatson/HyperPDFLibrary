// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks selection of saved validation data by padded and unpadded signature hashes.</summary>
public sealed class PdfSecurityStoreFuzzTests
{
    /// <summary>When both conventions exist, the full field's key takes precedence. An outlying length never matches a prefix.</summary>
    [Test]
    public void VriMatchesPaddedOrEncodedContents() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).Sample(static (bytes, crl) =>
        {
            byte[] padded = [.. bytes, 0];
            var prefixKey = Key(bytes);
            var fullKey = Key(padded);
            var prefix = new PdfValidationRelatedInfo(prefixKey, [bytes], [], [], null, null);
            var full = new PdfValidationRelatedInfo(fullKey, [], [], [], DateTimeOffset.UnixEpoch, padded);
            var entries = new Dictionary<string, PdfValidationRelatedInfo>(StringComparer.Ordinal) { [prefixKey] = prefix };
            var store = new PdfSecurityStore([], crl ? [] : [bytes], crl ? [bytes] : [], entries);
            if (store.FindVri(padded, bytes.Length) != prefix || store.FindVri(padded, -1) is not null || store.FindVri(padded, padded.Length) is not null)
            {
                return false;
            }

            entries.Add(fullKey, full);
            return store.FindVri(padded, bytes.Length) == full && PdfSecurityStore.Empty.FindVri(bytes, bytes.Length) is null
                && store.HasRevocationData && !PdfSecurityStore.Empty.HasRevocationData;
        });

    /// <summary>Computes the identifier required by PAdES for a VRI entry.</summary>
    /// <param name="bytes">The signed field, with or without its padding.</param>
    /// <returns>The uppercase SHA-1 digest.</returns>
    private static string Key(byte[] bytes) => Convert.ToHexString(Sha1Digest.Compute(bytes));
}
