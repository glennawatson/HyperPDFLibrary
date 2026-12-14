// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>The fields after the version of a certificate body.</summary>
internal enum CertificateField
{
    /// <summary>The serial number.</summary>
    Serial = 0,

    /// <summary>The signature algorithm.</summary>
    SignatureAlgorithm = 1,

    /// <summary>The issuer.</summary>
    Issuer = 2,

    /// <summary>The validity period.</summary>
    Validity = 3,

    /// <summary>The subject.</summary>
    Subject = 4,

    /// <summary>The public key.</summary>
    Key = 5,
}
