// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>An image the Markdown asks for, given to <see cref="PdfMarkdownOptions.ResolveImage"/>.</summary>
/// <param name="Source">The image's address as written, such as <c>images/chart.png</c>.</param>
/// <param name="AlternativeText">The image's alternative text, which the made inline should carry.</param>
/// <param name="Title">The image's title, or <see langword="null"/>.</param>
[DebuggerDisplay("PdfMarkdownImageRequest: {Source}")]
public sealed record PdfMarkdownImageRequest(string Source, string AlternativeText, string? Title);
