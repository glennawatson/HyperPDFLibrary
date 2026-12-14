// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Media.U3d;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that metadata flags survive decoding and only complete entries are returned.</summary>
public sealed class U3dMetadataDecoderFuzzTests
{
    /// <summary>The flags identifying an action and an external file, respectively.</summary>
    private const uint ActionOrFile = 0x300;

    /// <summary>The maximum number of entries retained by the metadata reader.</summary>
    private const int EntryLimit = 1_000;

    /// <summary>The number of generated sections.</summary>
    private const int Samples = 16;

    /// <summary>Text is preserved, binary bytes are skipped, and a cut-short value creates no entry.</summary>
    [Test]
    public void KeepsOnlyCompleteEntries() =>
        Gen.Select(Gen.UShort, Gen.Byte).Sample(
            static (attributes, payload) =>
            {
                const string key = "Units";
                var binary = (attributes & 1) != 0;
                var builder = new U3dModelBuilder(U3dLimits.Default, true, CancellationToken.None);
                var data = new U3dValueWriter(true).U32(1).U32(attributes).String(key);
                var label = new string('k', payload + 1);
                var bytes = (binary ? data.U32(1).U8(payload) : data.String(label)).ToArray();
                U3dMetadataDecoder.Read(payload, bytes, builder);
                var entry = builder.Metadata.Single();
                if (entry.Key != key || entry.Value != (binary ? string.Empty : label) || entry.Attributes != attributes
                    || entry.AsksToRun != ((attributes & ActionOrFile) != 0))
                {
                    return false;
                }

                for (var length = 0; length < bytes.Length; length++)
                {
                    U3dMetadataDecoder.Read(payload, bytes.AsMemory(0, length), builder);
                }

                return builder.Metadata.Count == 1 && builder.Problems.Length != 0;
            },
            iter: Samples);

    /// <summary>When more entries follow the limit, the earliest entries stay in their original order.</summary>
    [Test]
    public void StopsAtTheMetadataLimit() =>
        Gen.Byte.Sample(
            static extra =>
            {
                var count = EntryLimit + extra + 1;
                var data = new U3dValueWriter(true).U32((uint)count);
                for (var i = 0; i < count; i++)
                {
                    _ = data.U32(0).String("Entry").String(i == 0 ? "First" : "Next");
                }

                var builder = new U3dModelBuilder(U3dLimits.Default, true, CancellationToken.None);
                U3dMetadataDecoder.Read(extra, data.ToArray(), builder);
                return builder.Metadata.Count == EntryLimit && builder.Metadata[0].Value == "First" && builder.Metadata[^1].Value == "Next";
            },
            iter: Samples);
}
