// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>The contents of the key bit string.</summary>
internal enum CertificateKeyContents
{
    /// <summary>No bytes.</summary>
    Empty = 0,

    /// <summary>A sequence with a modulus.</summary>
    Modulus = 1,

    /// <summary>A sequence with a zero modulus.</summary>
    Zero = 2,

    /// <summary>A sequence with nothing in it.</summary>
    Bare = 3,
}
