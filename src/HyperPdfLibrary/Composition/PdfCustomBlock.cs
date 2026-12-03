// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>
/// A block drawn by a caller's <see cref="IPdfComponent"/>, laid out like any other block: it is given the width of its column,
/// moves to the next page when it does not fit, splits at its break points when it is taller than a page, and is shrunk with a
/// <see cref="PdfComposeIssue.OversizedContent"/> note when it cannot split. A component that throws is reported as
/// <see cref="PdfComposeIssue.ComponentFailed"/> and draws nothing.
/// </summary>
/// <param name="Component">The component.</param>
[DebuggerDisplay("PdfCustomBlock: {Component}")]
public sealed record PdfCustomBlock(IPdfComponent Component) : PdfBlock
{
    /// <summary>Gets what the component shows, for people who cannot see it; <see langword="null"/> marks it as decoration.</summary>
    public string? AlternativeText { get; init; }

    /// <summary>Gets the structure type of the component in a tagged document when it has alternative text; the default is Figure.</summary>
    public string StructureType { get; init; } = "Figure";

    /// <summary>Gets where the component sits between the left and right edges when it is narrower than its column.</summary>
    public PdfTextAlignment Alignment { get; init; }

    /// <summary>Gets the space above the component in points.</summary>
    public float SpaceBefore { get; init; }

    /// <summary>Gets the space below the component in points.</summary>
    public float SpaceAfter { get; init; }
}
