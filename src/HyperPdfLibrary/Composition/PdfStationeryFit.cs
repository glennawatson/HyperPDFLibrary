// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Composition;

/// <summary>How a stationery page is sized to the page it is drawn on.</summary>
public enum PdfStationeryFit
{
    /// <summary>Scaled the same way across and down until it just fits, and centred.</summary>
    Contain = 0,

    /// <summary>Stretched to fill the page exactly, which changes its shape when the sizes differ.</summary>
    Stretch = 1,

    /// <summary>At its own size, with its bottom left corner at the page's.</summary>
    ActualSize = 2,
}
