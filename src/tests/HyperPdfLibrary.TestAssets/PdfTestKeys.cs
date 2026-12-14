// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace HyperPdfLibrary.TestAssets;

/// <summary>
/// Makes the keys the tests and benchmarks sign and decrypt with. PDF fixes RSA and elliptic curve signatures and
/// recipients (ISO 32000-2 12.8 and 7.6.5), and ADEPT licences fix RSA. Neither has a post-quantum alternative, so the
/// tests must use these keys.
/// </summary>
public static class PdfTestKeys
{
    /// <summary>Makes a new P-256 ECDSA key.</summary>
    /// <returns>The key, which the caller disposes.</returns>
    public static ECDsa CreateEcdsa() => ECDsa.Create(ECCurve.NamedCurves.nistP256);

    /// <summary>Makes a new RSA key.</summary>
    /// <param name="bits">The key size in bits.</param>
    /// <returns>The key, which the caller disposes.</returns>
    public static RSA CreateRsa(int bits) => RSA.Create(bits);
}
