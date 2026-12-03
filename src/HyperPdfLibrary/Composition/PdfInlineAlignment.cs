// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>How an inline image, graphic or form field sits against the text around it.</summary>
public enum PdfInlineAlignment
{
    /// <summary>Its bottom sits on the baseline, like a capital letter.</summary>
    Baseline = 0,

    /// <summary>It is centred on the middle of the surrounding lower case letters.</summary>
    Middle = 1,

    /// <summary>Its top is level with the top of the surrounding text.</summary>
    Top = 2,

    /// <summary>Its bottom is level with the bottom of the surrounding text, below the baseline.</summary>
    Bottom = 3,
}
