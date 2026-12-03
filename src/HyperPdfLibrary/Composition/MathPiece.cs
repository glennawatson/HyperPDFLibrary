// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Creation;

namespace HyperPdfLibrary.Composition;

/// <summary>One thing a laid out formula draws: text at a baseline, or a path filled or stroked.</summary>
/// <param name="X">The x of the text's start.</param>
/// <param name="Y">The y of the text's baseline.</param>
/// <param name="Text">The text, or <see langword="null"/> for a path.</param>
/// <param name="Font">The font of the text.</param>
/// <param name="Size">The size of the text, or the width of a stroked path.</param>
/// <param name="Color">The colour.</param>
/// <param name="Path">The path, or <see langword="null"/> for text.</param>
/// <param name="Fill">Whether the path is filled rather than stroked.</param>
[DebuggerDisplay("MathPiece: {Text}")]
internal sealed record MathPiece(float X, float Y, string? Text, PdfCanvasFont? Font, float Size, PdfCanvasColor Color, PdfComponentPath? Path, bool Fill);
