// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>The shape of one name attribute.</summary>
internal enum CertificateNameAttribute
{
    /// <summary>A common name as UTF8String.</summary>
    Utf8 = 0,

    /// <summary>A common name as PrintableString.</summary>
    Printable = 1,

    /// <summary>A common name as IA5String.</summary>
    Ia5 = 2,

    /// <summary>A common name as BMPString.</summary>
    Bmp = 3,

    /// <summary>A common name in a string type that is not read.</summary>
    Visible = 4,

    /// <summary>A common name with no characters.</summary>
    Empty = 5,

    /// <summary>A common name attribute with no value.</summary>
    NoValue = 6,

    /// <summary>Another attribute.</summary>
    Organization = 7,

    /// <summary>An attribute that does not start with an object identifier.</summary>
    NotAnIdentifier = 8,
}
