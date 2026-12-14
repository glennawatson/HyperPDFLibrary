// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.TestAssets;

/// <summary>The certificate status a test OCSP response reports.</summary>
public enum OcspTestStatus
{
    /// <summary>The certificate is good.</summary>
    Good = 0,

    /// <summary>The certificate is revoked.</summary>
    Revoked = 1,

    /// <summary>The responder does not know the certificate.</summary>
    Unknown = 2,

    /// <summary>The status value is not one of the three the response may hold.</summary>
    Unclassed = 3,
}
