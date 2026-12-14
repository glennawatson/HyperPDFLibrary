// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Cms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks both legacy digest entry points, including their destination bounds.</summary>
public sealed class Sha1DigestFuzzTests
{
    /// <summary>The digests match the examples FIPS 180 publishes.</summary>
    /// <param name="message">The message, in ASCII.</param>
    /// <param name="digest">Its digest, in hexadecimal.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments("", "DA39A3EE5E6B4B0D3255BFEF95601890AFD80709")]
    [Arguments("abc", "A9993E364706816ABA3E25717850C26C9CD0D89D")]
    [Arguments("abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq", "84983E441C3BD26EBAAE4AA1F95129E5E54670F1")]
    public async Task DigestsMatchPublishedExamples(string message, string digest) =>
        await Assert.That(Convert.ToHexString(Sha1Digest.Compute(Encoding.ASCII.GetBytes(message)))).IsEqualTo(digest);

    /// <summary>The allocating and span overloads agree and leave bytes beyond the digest alone.</summary>
    [Test]
    public void HashOverloadsAgree() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte).Sample(static (bytes, marker) =>
        {
            var destination = new byte[Sha1Digest.Length + 1];
            destination[^1] = marker;
            var length = Sha1Digest.Compute(bytes, destination);
            return length == Sha1Digest.Length && destination[^1] == marker
                && destination.AsSpan(0, length).SequenceEqual(Sha1Digest.Compute(bytes));
        });
}
