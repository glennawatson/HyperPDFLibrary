// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Editing;

/// <summary>The separation dictionary each copied page gets, by output position.</summary>
/// <param name="Pages">The linked plates at their output positions. An unlinked copy has no entry.</param>
/// <param name="ColorantKey">The source's <c>/DeviceColorant</c> name.</param>
[DebuggerDisplay("SeparationCopyPlan: {Pages.Length} pages")]
internal sealed record SeparationCopyPlan(SeparationCopyPlan.LinkedPlate?[] Pages, PdfName ColorantKey)
{
    /// <summary>The complete set of data needed to copy a linked plate.</summary>
    /// <param name="Links">The output positions of this plate's group.</param>
    /// <param name="Page">The plate's colourant and colour space.</param>
    /// <param name="Source">Its original separation dictionary.</param>
    internal readonly record struct LinkedPlate(int[] Links, PdfSeparationPage Page, PdfDictionary Source);
}
