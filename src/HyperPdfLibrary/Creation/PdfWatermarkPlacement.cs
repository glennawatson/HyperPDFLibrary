// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Creation;

/// <summary>Whether a watermark is painted under or over the page's content.</summary>
public enum PdfWatermarkPlacement
{
    /// <summary>Under the content, above any background.</summary>
    Behind = 0,

    /// <summary>Over the content, headers and footers.</summary>
    InFront = 1,
}
