// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks style lookup for characters with a run and generated characters without one.</summary>
public sealed class TextStyleTableFuzzTests
{
    /// <summary>Missing runs use the neutral style and decorations are indexed by character, not by run.</summary>
    [Test]
    public void StylesUseCharacterDecorations() => Gen.Select(Gen.Byte, Gen.Enum<PdfTextDecorations>(), Gen.Bool).Sample(static (color, decoration, italic) =>
    {
        var flags = italic ? FontFlags.Italic : FontFlags.None;
        var run = new TextRunStyle(Matrix3x2.Identity, color, color, "Face", ParsedFontName.BoldWeight, flags);
        var table = new TextStyleTable([run], [-1, 0], [decoration, PdfTextDecorations.None]);
        var missing = table.Of(0);
        var shown = table.Of(1);
        return missing.Decorations == decoration && missing.FontName.Length == 0 && !missing.IsBold && !missing.IsItalic
            && shown.FontName == run.FontName && shown.IsItalic == italic && shown.IsBold && shown.FillColor == color && shown.StrokeColor == color
            && shown.Matrix == run.Matrix && shown.Decorations == PdfTextDecorations.None && (table with { Decorations = null }).Of(0).Decorations == PdfTextDecorations.None;
    });
}
