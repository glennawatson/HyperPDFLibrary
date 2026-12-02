// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Creation;

/// <summary>Which lines a flowed table draws when it has a border.</summary>
public enum PdfTableBorderMode
{
    /// <summary>Draws horizontal and vertical lines around cells.</summary>
    Grid = 0,

    /// <summary>Draws horizontal lines only, including at the top and bottom of the table.</summary>
    Horizontal = 1,
}
