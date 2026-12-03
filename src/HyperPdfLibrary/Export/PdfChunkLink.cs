// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Export;

/// <summary>A link in a chunk.</summary>
/// <param name="Text">The link's text.</param>
/// <param name="Uri">The address it goes to, as the document gives it.</param>
[DebuggerDisplay("PdfChunkLink: {Uri}")]
public sealed record PdfChunkLink(string Text, string Uri);
