// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Compat;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the key wrap length and integrity rules on each target framework.</summary>
public sealed class AesKeyWrappingFuzzTests
{
    /// <summary>The fewest octets a key can have.</summary>
    private const int MinimumLength = 16;

    /// <summary>The largest key used in these samples.</summary>
    private const int MaximumLength = 64;

    /// <summary>Valid inputs round-trip, and changing one wrapped byte fails the integrity check.</summary>
    [Test]
    public void WrappedKeyRoundTrips() =>
        Gen.Select(
                Gen.Byte.Array[MinimumLength],
                Gen.Int[MinimumLength / AesKeyWrapping.BlockLength, MaximumLength / AesKeyWrapping.BlockLength]
                    .SelectMany(static blocks => Gen.Byte.Array[blocks * AesKeyWrapping.BlockLength]),
                Gen.Byte)
            .Sample(static (kek, plain, position) =>
            {
                using var aes = Aes.Create();
                aes.Key = kek;
                var wrapped = new byte[plain.Length + AesKeyWrapping.BlockLength];
                var recovered = new byte[plain.Length];
                if (!AesKeyWrapping.TryWrap(aes, plain, wrapped) || !AesKeyWrapping.TryUnwrap(aes, wrapped, recovered)
                    || !plain.AsSpan().SequenceEqual(recovered))
                {
                    return false;
                }

                wrapped[position % wrapped.Length] ^= 1;
                return !AesKeyWrapping.TryUnwrap(aes, wrapped, recovered);
            });

    /// <summary>Both directions require whole blocks, at least two key blocks and the exact output size.</summary>
    [Test]
    public void LengthsMustMatch() =>
        Gen.Select(Gen.Byte.Array[0, MaximumLength], Gen.OneOf(-1, 0, 1)).Sample(static (plain, delta) =>
        {
            using var aes = Aes.Create();
            var wrapped = new byte[plain.Length + AesKeyWrapping.BlockLength + delta];
            var legal = plain.Length >= MinimumLength && plain.Length % AesKeyWrapping.BlockLength == 0 && delta == 0;
            return AesKeyWrapping.TryWrap(aes, plain, wrapped) == legal && AesKeyWrapping.TryUnwrap(aes, wrapped, new byte[plain.Length]) == legal;
        });
}
