// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace HyperPdfLibrary.Cms;

/// <summary>
/// Computes SHA-1 where a PDF or CMS standard fixes it: the public-key security handler's file key (ISO 32000 7.6.5.3),
/// the names of VRI entries (ISO 32000-2 12.8.4.3) and SHA-1 signatures in existing files. Nothing here hashes a password.
/// </summary>
internal static class Sha1Digest
{
    /// <summary>The length of a SHA-1 digest in bytes.</summary>
    internal const int Length = SHA1.HashSizeInBytes;

    /// <summary>Hashes data into a buffer.</summary>
    /// <param name="data">The data.</param>
    /// <param name="destination">A buffer of at least <see cref="Length"/> bytes.</param>
    /// <returns>The number of bytes written.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Compute(ReadOnlySpan<byte> data, Span<byte> destination) => CryptographicOperations.HashData(HashAlgorithmName.SHA1, data, destination);

    /// <summary>Hashes data.</summary>
    /// <param name="data">The data.</param>
    /// <returns>The digest.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte[] Compute(ReadOnlySpan<byte> data) => CryptographicOperations.HashData(HashAlgorithmName.SHA1, data);
}
