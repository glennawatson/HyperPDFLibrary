// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text;

namespace HyperPdfLibrary.Composition;

/// <summary>Pieces of a formula one after another on the same baseline.</summary>
/// <param name="Items">The pieces.</param>
[DebuggerDisplay("PdfMathRow: {Items.Count} items")]
public sealed record PdfMathRow(IReadOnlyList<PdfMathNode> Items) : PdfMathNode
{
    /// <inheritdoc/>
    public override string ToLinearText()
    {
        var text = new StringBuilder();
        foreach (var item in Items)
        {
            _ = text.Append(item.ToLinearText());
        }

        return text.ToString();
    }
}
