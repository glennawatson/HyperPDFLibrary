// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Creation;

/// <summary>An outline entry made by a flow heading, recorded where the heading was drawn.</summary>
/// <param name="Level">The heading level, from 1.</param>
/// <param name="Title">The title shown in the outline.</param>
/// <param name="Page">The page the heading is on.</param>
/// <param name="Left">The left edge of the heading's line.</param>
/// <param name="Top">The top of the heading's first line.</param>
[DebuggerDisplay("FlowOutlineEntry: {Level} {Title}")]
internal readonly record struct FlowOutlineEntry(int Level, string Title, PdfObjectId Page, float Left, float Top);
