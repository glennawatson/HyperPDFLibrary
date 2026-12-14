// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Security;

/// <summary>How a test envelope names the originator of a key agreement.</summary>
public enum CmsOriginatorShape
{
    /// <summary>An originator public key.</summary>
    PublicKey = 0,

    /// <summary>A subject key identifier, which ephemeral-static ECDH does not use.</summary>
    KeyIdentifier = 1,

    /// <summary>A public key of another algorithm.</summary>
    OtherAlgorithm = 2,
}
