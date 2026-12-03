// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.Export;

/// <summary>A piece of a node's inline content.</summary>
/// <param name="Text">The text.</param>
/// <param name="Uri">The address the text links to, or <see langword="null"/> for plain text.</param>
[DebuggerDisplay("InlinePiece: {Text}")]
internal readonly record struct InlinePiece(string Text, string? Uri);
