// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Conformance;

/// <summary>A pair of resolved PDF values compared with the same remaining nesting allowance.</summary>
/// <param name="Left">The first value.</param>
/// <param name="Right">The second value.</param>
/// <param name="Depth">The depth of this comparison.</param>
internal readonly record struct PdfAComparedValues(PdfValue Left, PdfValue Right, int Depth);
