// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Creation;

/// <summary>The pages one flow added, shared by its header and footer jobs so they can show the flow's page count once it is known.</summary>
[DebuggerDisplay("FlowSection: {PageCount} pages")]
internal sealed class FlowSection
{
    /// <summary>Initializes a new instance of the <see cref="FlowSection"/> class.</summary>
    /// <param name="firstPageNumber">The number the flow's first page shows, or <see langword="null"/> to use its place in the document.</param>
    internal FlowSection(int? firstPageNumber) => FirstPageNumber = firstPageNumber;

    /// <summary>Gets the number the flow's first page shows, or <see langword="null"/> to use its place in the document.</summary>
    internal int? FirstPageNumber { get; }

    /// <summary>Gets or sets the number of pages the flow added; set when the flow ends.</summary>
    internal int PageCount { get; set; }
}
