// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>The room a component has, given to <see cref="IPdfComponent.Measure"/>.</summary>
/// <param name="AvailableWidth">The width of the column or cell it is placed in, in points.</param>
/// <param name="AvailableHeight">The height of a whole column, the most one piece of it can take, in points.</param>
/// <param name="Styles">The document's styles, for fonts and colours.</param>
[DebuggerDisplay("PdfComponentMeasureContext: {AvailableWidth} x {AvailableHeight}")]
public sealed record PdfComponentMeasureContext(float AvailableWidth, float AvailableHeight, PdfStyleSheet Styles);
