// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace HyperPdfLibrary.Tests.Security;

/// <summary>
/// Makes the P-256 ECDSA keys the tests sign certificates and OCSP responses with. PDF fixes elliptic curve signatures and
/// ECDH recipients (ISO 32000-2 12.8 and 7.6.5), and has no post-quantum alternative, so the tests must use these keys.
/// </summary>
internal static class P256TestKeys
{
    /// <summary>Makes a new P-256 ECDSA key.</summary>
    /// <returns>The key, which the caller disposes.</returns>
    internal static ECDsa CreateEcdsa() => ECDsa.Create(ECCurve.NamedCurves.nistP256);
}
