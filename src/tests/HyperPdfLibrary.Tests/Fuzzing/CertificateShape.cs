// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Which parts a synthetic certificate has.</summary>
/// <param name="Version">Whether the version field is present.</param>
/// <param name="Count">How many fields follow the version.</param>
/// <param name="Subject">The attribute sets of the subject.</param>
/// <param name="KeyParts">How many parts the public key has: none, the algorithm, or the algorithm and the key.</param>
/// <param name="Algorithm">The key's algorithm.</param>
/// <param name="Bits">The key's contents.</param>
internal sealed record CertificateShape(
    bool Version,
    int Count,
    IReadOnlyList<CertificateNameAttribute[]> Subject,
    int KeyParts,
    CertificateKeyAlgorithm Algorithm,
    CertificateKeyContents Bits)
{
    /// <summary>The parts of a whole public key.</summary>
    internal const int WholeKey = 2;

    /// <summary>Gets a complete certificate with an RSA key.</summary>
    internal static CertificateShape Complete { get; } =
        new(true, SyntheticCertificates.Fields, [[CertificateNameAttribute.Utf8]], WholeKey, CertificateKeyAlgorithm.Rsa, CertificateKeyContents.Modulus);
}
