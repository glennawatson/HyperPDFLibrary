// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks CID-to-Unicode scalar limits and per-service collection caching.</summary>
public sealed class CidToUnicodeTableFuzzTests
{
    /// <summary>Invalid counts, deltas and supplementary references are rejected before an unusable table can be cached.</summary>
    [Test]
    public void InvalidUnicodeTableFieldsAreRejected() => Gen.Byte.Sample(static seed =>
    {
        byte[][] invalid = [[], [0x03, seed], [0x02, 0x81, 0x80, 0x04], [0x02, 0x03, 1], [0x02, 1, 1, 0],
            [0x02, 1, 0x80, 0x80, 0x08, 0], [0x02, 1, 0x80, 0xE0, 0x06, 0], [0x02, 0, 0x81, 0x10],
            [0x02, 0, 0x03, seed], [0x02, 0, 1, 0x7F], [0x02, 0, 1, 0x80, 0x80, 0x44]];
        foreach (var bytes in invalid)
        {
            try
            {
                _ = CidToUnicodeTable.Parse(bytes);
                return false;
            }
            catch (PdfException)
            {
                // Invalid packed fields cannot be turned into valid Unicode entries.
            }
        }

        return true;
    });

    /// <summary>Each offline service reuses its selected collection; no Unicode data is needed for an unspecified collection.</summary>
    /// <param name="cancellationToken">Cancels data preparation.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task CollectionSelectionAndReuse(CancellationToken cancellationToken) => Gen.OneOf(Enum.GetValues<CjkScript>()).SampleAsync(async script =>
    {
        var resources = new PdfFontResources(PdfFontDataMode.Offline, null);
        var before = CidToUnicodeTable.Get(resources, script);
        await CidToUnicodeTable.EnsureAsync(resources, script, cancellationToken);
        var after = CidToUnicodeTable.Get(resources, script);
        if (after is not null && !CidToUnicodeTable.Read(script).Values.AsSpan().SequenceEqual(after.Values))
        {
            return false;
        }

        return ReferenceEquals(after, CidToUnicodeTable.Get(resources, script)) && (script == CjkScript.None ? before is null && after is null : before is not null && after is not null)
            && CidToUnicodeTable.Get(resources, (CjkScript)byte.MaxValue) is null;
    });
}
