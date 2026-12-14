// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Generation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks generated Unicode and CMap resources by reading them through the runtime font loader.</summary>
public sealed class PackedTablesFuzzTests
{
    /// <summary>The first scalar outside the basic multilingual plane.</summary>
    private const int SupplementaryStart = char.MaxValue + 1;

    /// <summary>Each surrogate slot can encode one distinct supplementary value.</summary>
    private const int SideCapacity = 0x800;

    /// <summary>Mixed BMP, supplementary, repeated and absent entries round-trip, including trailing empty slots.</summary>
    [Test]
    public void UnicodeRoundTrips() => FuzzInputs.Bytes.Sample(static bytes =>
    {
        var values = bytes.Select(static b => (b & 1) != 0 ? SupplementaryStart + b : b).Append(0).ToArray();
        var table = CidToUnicodeTable.Parse(PackedTables.PackUnicode(values));
        for (var i = 0; i < values.Length; i++)
        {
            if (table.Lookup(i) != values[i])
            {
                return false;
            }
        }

        return table.Lookup(-1) == 0 && table.Lookup(values.Length) == 0;
    });

    /// <summary>Surrogates and a side table with more distinct supplementary values than slots are rejected.</summary>
    [Test]
    public void UnrepresentableScalarsAreRejected() => Gen.Byte.Sample(static offset =>
    {
        const char FirstSurrogate = '\uD800';
        foreach (var values in new[] { new[] { FirstSurrogate + offset }, Enumerable.Range(SupplementaryStart + offset, SideCapacity + 1).ToArray() })
        {
            try
            {
                _ = PackedTables.PackUnicode(values);
                return false;
            }
            catch (InvalidDataException)
            {
                // Neither input can be represented by the packed scalar table.
            }
        }

        return true;
    });

    /// <summary>Sorting, merging and replacing equal codes keeps the last mapping and still preserves disjoint ranges.</summary>
    [Test]
    public void PackedCMapsRetainTheirMappings() => Gen.Select(Gen.Byte, Gen.Bool, Gen.OneOf("UCS2", "UTF16", "UTF32", "National")).Sample(static (code, vertical, name) =>
    {
        const int Gap = 4;
        var first = (uint)code + 1;
        CidRange[] ranges = [new(first + Gap, first + Gap, 1), new(first, first, 0), new(first, first, code), new(first + 1, first + 1, code + 1)];
        var map = new BinaryCMapData(string.Empty, vertical, [new(1, 0, byte.MaxValue), new(sizeof(ushort), 0, ushort.MaxValue)], ranges, []);
        var maps = new Dictionary<string, BinaryCMapData>(StringComparer.Ordinal) { [name] = map };
        var packed = PackedTables.PackCMap(maps, name, Collections.All[0]);
        var loaded = PredefinedCMaps.Parse(new(), packed);
        var expectedCoding = name switch
        {
            "UCS2" => CidCoding.Ucs2,
            "UTF16" => CidCoding.Utf16,
            "UTF32" => CidCoding.Utf32,
            _ => CidCoding.Native,
        };
        return loaded.Map.ToCid((int)first) == code && loaded.Map.ToCid((int)first + 1) == code + 1 && loaded.Map.ToCid((int)first + Gap) == 1
            && loaded.Map.IsVertical == vertical && loaded.Coding == expectedCoding;
    });
}
