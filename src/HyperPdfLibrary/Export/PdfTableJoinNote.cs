// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Export;

/// <summary>A note about two tables on neighbouring pages that looked related but were not joined.</summary>
/// <param name="PageIndex">The zero based page the second table starts on.</param>
/// <param name="Message">Why they were kept apart.</param>
[DebuggerDisplay("PdfTableJoinNote: page {PageIndex}")]
public sealed record PdfTableJoinNote(int PageIndex, string Message);
