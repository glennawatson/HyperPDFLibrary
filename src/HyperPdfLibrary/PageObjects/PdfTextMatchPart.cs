// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperPdfLibrary.PageObjects;

/// <summary>The glyphs of one text object that a match covers.</summary>
/// <param name="Text">The text object.</param>
/// <param name="FirstGlyph">The first glyph covered.</param>
/// <param name="GlyphCount">How many glyphs are covered.</param>
[DebuggerDisplay("PdfTextMatchPart: object {Text.Index}, glyphs {FirstGlyph} + {GlyphCount}")]
public sealed record PdfTextMatchPart(PdfTextObject Text, int FirstGlyph, int GlyphCount);
