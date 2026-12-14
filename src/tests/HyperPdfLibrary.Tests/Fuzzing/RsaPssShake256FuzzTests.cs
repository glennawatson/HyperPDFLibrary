// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.Cms;
using HyperPdfLibrary.Signatures;
using HyperPdfLibrary.Tests.Signatures;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the public-key and encoding boundaries of RSA-PSS with a SHAKE mask.</summary>
public sealed class RsaPssShake256FuzzTests
{
    /// <summary>The length of the sample encoded messages in octets.</summary>
    private const int EncodedLength = 160;

    /// <summary>All but the high bit of the encoded message are available.</summary>
    private const int EncodedBits = (EncodedLength * 8) - 1;

    /// <summary>The length of the zero prefix of the salted message hash.</summary>
    private const int ZeroPrefix = 8;

    /// <summary>One more octet than the largest accepted public modulus.</summary>
    private const int Oversize = 2049;

    /// <summary>A PSS encoding must bind its salt, its delimiter and the entire message hash.</summary>
    [Test]
    public void EncodedMessageBindsAllParts()
    {
        Sha3SignatureValidationTests.RequireDigest(PdfDigestMethod.Shake256);
        FuzzInputs.Bytes.Sample(static message =>
        {
            var hash = Shake256.HashData(message, RsaPssShake256.HashLength);
            var salt = Shake256.HashData([1, .. message], RsaPssShake256.HashLength);
            var expected = Shake256.HashData([.. new byte[ZeroPrefix], .. hash, .. salt], RsaPssShake256.HashLength);
            var block = Shake256.HashData(expected, EncodedLength - expected.Length - 1);
            var separator = block.Length - salt.Length - 1;
            block[separator] ^= 1;
            for (var i = 0; i < salt.Length; i++)
            {
                block[separator + 1 + i] ^= salt[i];
            }

            block[0] &= 0x7F;
            byte[] encoded = [.. block, .. expected, 0xBC];
            return RsaPssShake256.Check(encoded.ToArray(), hash, EncodedBits) && Reject(0, 0x80)
                && Reject(1, 1) && Reject(separator, 1) && Reject(separator + 1, 1) && Reject(encoded.Length - 1, 1);

            bool Reject(int index, byte difference)
            {
                var copy = encoded.ToArray();
                copy[index] ^= difference;
                return !RsaPssShake256.Check(copy, hash, EncodedBits);
            }
        });
    }

    /// <summary>A representative must fit both the public modulus and the shorter encoded-message buffer.</summary>
    [Test]
    public void RejectsUnrepresentableMessages() =>
        FuzzInputs.Bytes.Sample(static input =>
        {
            var hash = SHA512.HashData(input);
            var key = new RSAParameters { Modulus = [1, 1, 1], Exponent = [0x03] };
            var large = new RSAParameters { Modulus = new byte[Oversize], Exponent = [0x03] };
            large.Modulus[0] = 1;
            return !RsaPssShake256.Verify(key, hash.AsSpan(1), [0, 0, 1])
                && !RsaPssShake256.Verify(key, hash, [0, 1]) && !RsaPssShake256.Verify(large, hash, large.Modulus)
                && !RsaPssShake256.Verify(key, hash, key.Modulus) && !RsaPssShake256.Verify(key, hash, [1, 1, 0])
                && !RsaPssShake256.Verify(key, hash, [0, 0, 1]);
        });
}
