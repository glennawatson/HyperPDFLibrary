// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Comparison;

/// <summary>A document information field that differs.</summary>
/// <param name="Field">The field, such as <c>Title</c>.</param>
/// <param name="Before">The first document's value, or <see langword="null"/>.</param>
/// <param name="After">The second document's value, or <see langword="null"/>.</param>
[DebuggerDisplay("PdfMetadataChange: {Field}")]
public sealed record PdfMetadataChange(string Field, string? Before, string? After);
