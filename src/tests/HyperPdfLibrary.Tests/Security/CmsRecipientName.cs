// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Security;

/// <summary>How a test envelope names a recipient certificate.</summary>
public enum CmsRecipientName
{
    /// <summary>The certificate's issuer and serial number.</summary>
    IssuerAndSerial = 0,

    /// <summary>The certificate's issuer with another serial number.</summary>
    OtherSerial = 1,

    /// <summary>The certificate's subject key identifier.</summary>
    KeyIdentifier = 2,

    /// <summary>Another subject key identifier.</summary>
    OtherKeyIdentifier = 3,
}
