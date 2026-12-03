// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Comparison;

/// <summary>How a page differs between two documents.</summary>
public enum PdfPageChangeKind
{
    /// <summary>The page is in both and nothing compared differs.</summary>
    Unchanged = 0,

    /// <summary>The page is in both, and its text, rotation or pixels differ.</summary>
    Changed = 1,

    /// <summary>The page is only in the second document.</summary>
    Inserted = 2,

    /// <summary>The page is only in the first document.</summary>
    Deleted = 3,

    /// <summary>The page is in both with the same text, at a place out of order with the other pages.</summary>
    Moved = 4,
}
