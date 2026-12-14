// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Generation;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks preference for explicit mappings and ordinary Unicode scalars on both storage paths.</summary>
public sealed class BinaryUnicodeFallbackFuzzTests
{
    /// <summary>Fallback table large enough to rent its working storage.</summary>
    private const int Large = 300;

    /// <summary>Each CID receives its first ordinary candidate, never overwriting an explicit mapping.</summary>
    [Test]
    public void OrdinaryMappingsWin() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, large) =>
    {
        const int Small = 8;
        const int Angstrom = 0x212B;
        const int CapitalARing = 0x00C5;
        const int Surrogate = 0xD800;
        var values = new int[large ? Large : Small];
        var destination = seed % (values.Length - 1);
        var explicitIndex = destination + 1;
        values[explicitIndex] = 'z';
        foreach (var special in new uint[] { 0x2E80, 0xFE10, 0xE000 })
        {
            values[destination] = 0;
            CidRange[] ranges =
            [
                new(Surrogate, Surrogate, destination),
                new(special, special, destination),
                new(Angstrom, Angstrom, destination),
                new('a', 'b', destination),
                new('a', 'b', -1),
                new('a', 'b', int.MaxValue),
            ];
            BinaryUnicodeFallback.Fill(values, ranges);
            if (values[destination] != CapitalARing || values[explicitIndex] != 'z')
            {
                return false;
            }
        }

        BinaryUnicodeFallback.Fill([], [new(1, 1, 1)]);
        BinaryUnicodeFallback.Fill(values, []);
        int[] full = [seed + 1];
        BinaryUnicodeFallback.Fill(full, [new(1, 1, 0)]);
        return full[0] == seed + 1;
    });

    /// <summary>Unmapped scalars outside and inside the canonical lookup table remain unchanged.</summary>
    [Test]
    public void NoncanonicalScalarsRemainUnchanged() => Gen.Byte.Sample(static seed =>
    {
        foreach (var scalar in new uint[] { 0x40, 0x4000, 0xFB00, 0xFE70, 0x100000 })
        {
            int[] values = [0];
            BinaryUnicodeFallback.Fill(values, [new(scalar, scalar, 0), new(seed, seed, 0)]);
            if (values[0] != scalar)
            {
                return false;
            }
        }

        return true;
    });
}
