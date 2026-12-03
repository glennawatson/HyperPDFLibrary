// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Composition;

/// <summary>Where the layout placed one interactive form control.</summary>
/// <param name="Field">The control.</param>
/// <param name="PageNumber">The page, counted from 1.</param>
/// <param name="Bounds">The widget's rectangle in points, from the bottom left corner of the page.</param>
[DebuggerDisplay("PdfComposedWidget: {Field.Name} on page {PageNumber}")]
public sealed record PdfComposedWidget(PdfFormField Field, int PageNumber, PdfRectangle Bounds);
