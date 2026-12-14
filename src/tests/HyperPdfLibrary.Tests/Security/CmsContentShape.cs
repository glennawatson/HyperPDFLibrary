// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Security;

/// <summary>How a test envelope writes its encrypted content.</summary>
public enum CmsContentShape
{
    /// <summary>A primitive <c>[0]</c> octet string.</summary>
    Primitive = 0,

    /// <summary>A constructed string in two parts.</summary>
    Constructed = 1,

    /// <summary>No content at all.</summary>
    Absent = 2,

    /// <summary>A cipher text that is not whole blocks.</summary>
    Odd = 3,

    /// <summary>A cipher text whose padding is wrong.</summary>
    BadPadding = 4,

    /// <summary>An initialisation vector one byte short.</summary>
    ShortIv = 5,

    /// <summary>A NULL where the initialisation vector belongs.</summary>
    NullIv = 6,
}
