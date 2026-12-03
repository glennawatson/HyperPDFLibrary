// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.TextLayer;

/// <summary>The host's text recogniser for one region of a page.</summary>
/// <param name="region">The region, its geometry and, when a renderer was given, its pixels.</param>
/// <param name="cancellationToken">Cancels recognition.</param>
/// <returns>The words found, with bounds in the region's pixels, or <see langword="null"/> for none.</returns>
public delegate ValueTask<IReadOnlyList<PdfOcrWord>?> PdfRegionRecogniser(PdfOcrRegion region, CancellationToken cancellationToken);
