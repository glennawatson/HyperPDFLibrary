// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Comparison;

/// <summary>How two documents differ.</summary>
/// <param name="Pages">Each page's comparison, in the second document's order with deleted pages where they were.</param>
/// <param name="MetadataChanges">The document information fields that differ.</param>
[DebuggerDisplay("PdfComparisonResult: {Pages.Count} pages")]
public sealed record PdfComparisonResult(IReadOnlyList<PdfPageComparison> Pages, IReadOnlyList<PdfMetadataChange> MetadataChanges)
{
    /// <summary>Gets a value indicating whether any page differs; metadata alone does not count.</summary>
    public bool HasPageChanges
    {
        get
        {
            foreach (var page in Pages)
            {
                if (page.Kind != PdfPageChangeKind.Unchanged)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
