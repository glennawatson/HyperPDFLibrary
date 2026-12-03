// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Creation;

/// <summary>Which pages of a flow get a watermark or background. Odd and even count the document's pages from 1.</summary>
public enum PdfPageSelection
{
    /// <summary>Every page.</summary>
    All = 0,

    /// <summary>Only the first page of the flow.</summary>
    First = 1,

    /// <summary>Every page except the first page of the flow.</summary>
    AllButFirst = 2,

    /// <summary>Pages 1, 3, 5 and so on.</summary>
    Odd = 3,

    /// <summary>Pages 2, 4, 6 and so on.</summary>
    Even = 4,
}
