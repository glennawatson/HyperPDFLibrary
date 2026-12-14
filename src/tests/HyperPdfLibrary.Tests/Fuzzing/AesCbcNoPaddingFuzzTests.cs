// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the hardware AES-CBC implementation against the platform cipher for all standard key sizes.</summary>
public sealed class AesCbcNoPaddingFuzzTests
{
    /// <summary>The middle AES key size in bytes.</summary>
    private const int Key192 = 24;

    /// <summary>The largest AES key size in bytes.</summary>
    private const int Key256 = 32;

    /// <summary>Encryption matches AES-CBC without padding, and no invalid input may change the caller's destination.</summary>
    /// <remarks>The same property runs on both architectures. The Arm AES instructions cannot execute on x86, or AES-NI on Arm.</remarks>
    [Test]
    public void EncryptionMatchesThePlatformCipher() =>
        Gen.Select(Gen.Byte.Array[Key256], Gen.Byte.Array[AesCbcNoPadding.BlockLength], FuzzInputs.Bytes).Sample(static (key, iv, input) =>
        {
            var size = input.Length - (input.Length % AesCbcNoPadding.BlockLength);
            var plain = input.AsSpan(0, size);
            var destination = new byte[size + 1];
            foreach (var keyLength in new[] { AesCbcNoPadding.BlockLength, Key192, Key256 })
            {
                using var aes = Aes.Create();
                aes.Key = key[..keyLength];
                var expected = aes.EncryptCbc(plain, iv, PaddingMode.None);
                var output = destination.AsSpan(0, size);
                var encrypted = AesCbcNoPadding.TryEncrypt(key.AsSpan(0, keyLength), iv, plain, output);
                if (encrypted != AesCbcNoPadding.IsAccelerated || (encrypted && !output.SequenceEqual(expected)))
                {
                    return false;
                }
            }

            Array.Fill(destination, byte.MaxValue);
            return !AesCbcNoPadding.TryEncrypt(key.AsSpan(1), iv, plain, destination)
                && !AesCbcNoPadding.TryEncrypt(key, iv.AsSpan(1), plain, destination)
                && !AesCbcNoPadding.TryEncrypt(key, iv, [1], destination)
                && !AesCbcNoPadding.TryEncrypt(key, iv, iv, []) && !destination.AsSpan().ContainsAnyExcept(byte.MaxValue)
                && !AesCbcNoPadding.CanEncrypt(false, key.Length, iv.Length, size);
        });

    /// <summary>The fallback gives the same cipher text as the CPU's instructions.</summary>
    [Test]
    public void EitherPathEncryptsTheSame() =>
        Gen.Select(Gen.Byte.Array[Key256], Gen.Byte.Array[AesCbcNoPadding.BlockLength], FuzzInputs.Bytes).Sample(static (key, iv, input) =>
        {
            var plain = input.AsSpan(0, input.Length - (input.Length % AesCbcNoPadding.BlockLength));
            var first = new byte[plain.Length];
            var second = new byte[plain.Length];
            AesCbcNoPadding.EncryptOrFallBack(true, key, iv, plain, first);
            AesCbcNoPadding.EncryptOrFallBack(false, key, iv, plain, second);
            return first.AsSpan().SequenceEqual(second);
        });

    /// <summary>The instructions are used only when the CPU has them and they give the answers of FIPS 197.</summary>
    [Test]
    public void TrustsTheInstructionsOnlyWithTheRightAnswers() =>
        Gen.Byte.Array[AesCbcNoPadding.BlockLength].Sample(static wrong =>
        {
            if (!AesCbcNoPadding.IsAccelerated)
            {
                Skip.Test("This processor has no AES instructions.");
            }

            var right = Convert.FromHexString("69C4E0D86A7B0430D8CDB78070B4C55A");
            return !AesCbcNoPadding.Usable(false) && AesCbcNoPadding.Usable(true)
                && !AesCbcNoPadding.PassesKnownAnswers(wrong, wrong)
                && !AesCbcNoPadding.PassesKnownAnswers(right, wrong);
        });

    /// <summary>SubWord of FIPS 197, 5.2 with AES-NI gives the example of Appendix A.1, one substitution for each byte.</summary>
    /// <returns>The assertion.</returns>
    [Test]
    public async Task SubstitutesEachByteOfAWord()
    {
        if (!System.Runtime.Intrinsics.X86.Aes.IsSupported)
        {
            Skip.Test("This processor has no AES-NI.");
        }

        // The words are little-endian: the bytes cf 4f 3c 09 become 8a 84 eb 01, and zero becomes 0x63 in every place.
        await Assert.That(AesCbcNoPadding.SubWordX86(0x093C4FCFU)).IsEqualTo(0x01EB848AU);
        await Assert.That(AesCbcNoPadding.SubWordX86(0U)).IsEqualTo(0x63636363U);
    }
}
