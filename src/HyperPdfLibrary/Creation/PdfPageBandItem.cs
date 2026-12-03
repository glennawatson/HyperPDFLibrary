// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>One piece of a header or footer; items with the same alignment sit side by side in the order given.</summary>
[DebuggerDisplay("PdfPageBandItem: {Alignment}")]
public abstract record PdfPageBandItem
{
    /// <summary>Initializes a new instance of the <see cref="PdfPageBandItem"/> class.</summary>
    private protected PdfPageBandItem()
    {
    }

    /// <summary>Gets where the item sits between the left and right page margins.</summary>
    public PdfTableAlignment Alignment { get; init; }
}
