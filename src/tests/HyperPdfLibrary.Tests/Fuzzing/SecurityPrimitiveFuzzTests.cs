// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Asn1;
using System.Security.Cryptography;
using CsCheck;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Security;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the hashing and DER writing the security layer builds on against the platform's own.</summary>
public sealed class SecurityPrimitiveFuzzTests
{
    /// <summary>The number of inputs sampled.</summary>
    private const int Samples = 8;

    /// <summary>The bytes of an MD5 hash.</summary>
    private const int HashLength = 16;

    /// <summary>The bytes of a chunk read from a file.</summary>
    private const int ChunkLength = 1 << 16;

    /// <summary>The fewest elements that no longer sort on the stack.</summary>
    private const int ManyElements = 33;

    /// <summary>The most elements written.</summary>
    private const int MaxElements = 40;

    /// <summary>The longest element written.</summary>
    private const int MaxElement = 8;

    /// <summary>The nesting the writer needs.</summary>
    private const int Depth = 4;

    /// <summary>The bytes the writer starts with.</summary>
    private const int Capacity = 16;

    /// <summary>The tag of a SET.</summary>
    private const byte SetTag = 0x31;

    /// <summary>A file hashes the same however many chunks it takes.</summary>
    [Test]
    public void HashesFilesOfAnyLength() =>
        Gen.Select(Gen.Int[0, 2], Gen.Int[-1, 1], Gen.Byte).Sample(
            static (chunks, offset, value) =>
            {
                var data = new byte[Math.Max(0, (chunks * ChunkLength) + offset)];
                Array.Fill(data, value);
                using var source = new MemoryPdfByteSource(data);
                Span<byte> digest = stackalloc byte[HashLength];
                Span<byte> whole = stackalloc byte[HashLength];
                var length = Md5.HashData(source, digest);
                _ = Md5.HashData(data, whole);
                return length == HashLength && CryptographicOperations.FixedTimeEquals(digest, whole);
            },
            iter: Samples);

    /// <summary>A SET OF sorts as the platform's DER writer sorts it at every size, and disposing twice does nothing.</summary>
    [Test]
    public void SortsSetsOfAnySize() =>
        Gen.Select(Gen.Byte.Array[0, MaxElement].Array[0, MaxElements], Gen.Byte.Array[0, MaxElement].Array[ManyElements]).Sample(
            static (few, many) => Sorted(few) && Sorted(many),
            iter: Samples);

    /// <summary>Writes octet strings as a SET OF both ways.</summary>
    /// <param name="elements">The contents of the octet strings.</param>
    /// <returns>Whether the encodings match.</returns>
    private static bool Sorted(byte[][] elements)
    {
        var expected = new AsnWriter(AsnEncodingRules.DER);
        using (expected.PushSetOf())
        {
            foreach (var element in elements)
            {
                expected.WriteOctetString(element);
            }
        }

        var writer = new DerWriter(stackalloc int[Depth], Capacity);
        writer.Begin(SetTag);
        foreach (var element in elements)
        {
            writer.WriteOctetString(element);
        }

        writer.EndSetOf();
        var actual = writer.ToArray();
        writer.Dispose();
        writer.Dispose();
        return actual.AsSpan().SequenceEqual(expected.Encode());
    }
}
