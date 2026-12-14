// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>The algorithm of a public key.</summary>
internal enum CertificateKeyAlgorithm
{
    /// <summary>An empty algorithm identifier.</summary>
    None = 0,

    /// <summary>An RSA key.</summary>
    Rsa = 1,

    /// <summary>A P-256 key.</summary>
    P256 = 2,

    /// <summary>An elliptic-curve key on a curve with an unlisted name.</summary>
    UnknownCurve = 3,

    /// <summary>An elliptic-curve key with explicit parameters.</summary>
    ExplicitCurve = 4,

    /// <summary>An elliptic-curve key with no parameters.</summary>
    NoCurve = 5,

    /// <summary>A key of another kind.</summary>
    Ed25519 = 6,
}
