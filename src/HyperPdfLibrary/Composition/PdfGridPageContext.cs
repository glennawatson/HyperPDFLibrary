// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Which rows of a table sit on one of its pages, given to <see cref="PdfGrid.CarriedForward"/> and
/// <see cref="PdfGrid.BroughtForward"/> so they can add up the caller's own data for a page subtotal or a running balance.
/// Row indices count from 0 over <see cref="PdfGrid.Rows"/>, header rows included.
/// </summary>
/// <param name="PageIndex">The table's page the rows are on, counted from 0 for the page the table starts on.</param>
/// <param name="FirstRowOnPage">The first row finished on the page.</param>
/// <param name="EndRowOnPage">The place after the last row finished on the page; equal to <paramref name="FirstRowOnPage"/> when none finished there.</param>
/// <param name="FirstDataRow">The first row after the header rows, so the rows from it to <paramref name="EndRowOnPage"/> are every row finished so far.</param>
[DebuggerDisplay("PdfGridPageContext: page {PageIndex}, rows {FirstRowOnPage}..{EndRowOnPage}")]
public sealed record PdfGridPageContext(int PageIndex, int FirstRowOnPage, int EndRowOnPage, int FirstDataRow);
