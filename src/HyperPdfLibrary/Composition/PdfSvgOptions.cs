// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// Limits on the SVG that <see cref="PdfSvgImage.Parse(string, PdfSvgOptions)"/> reads. SVG is read without document type
/// declarations, entities, scripts or any outside resource whatever these say; they only bound the work a large or hostile file
/// can cause.
/// </summary>
[DebuggerDisplay("PdfSvgOptions: {MaximumElements} elements")]
public sealed record PdfSvgOptions
{
    /// <summary>The default most characters read.</summary>
    private const int DefaultLength = 8 * 1024 * 1024;

    /// <summary>The default most elements read.</summary>
    private const int DefaultElements = 100_000;

    /// <summary>The default deepest nesting of elements.</summary>
    private const int DefaultDepth = 64;

    /// <summary>The default most path commands read.</summary>
    private const int DefaultPathCommands = 1_000_000;

    /// <summary>Gets the options with the default limits.</summary>
    public static PdfSvgOptions Default { get; } = new();

    /// <summary>Gets the most characters the SVG may have. It also bounds what <c>use</c> elements and clip paths make it read again.</summary>
    public int MaximumLength { get; init; } = DefaultLength;

    /// <summary>Gets the most elements the SVG may have, and may draw counting each one a <c>use</c> draws again.</summary>
    public int MaximumElements { get; init; } = DefaultElements;

    /// <summary>Gets the deepest the SVG's elements may nest, counting each <c>use</c> it follows.</summary>
    public int MaximumDepth { get; init; } = DefaultDepth;

    /// <summary>Gets the most path commands all the SVG's paths may have together.</summary>
    public int MaximumPathCommands { get; init; } = DefaultPathCommands;
}
