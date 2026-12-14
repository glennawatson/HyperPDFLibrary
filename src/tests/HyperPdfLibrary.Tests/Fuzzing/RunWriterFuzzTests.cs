// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the placement operators and replacement text boundaries of shaped PDF text.</summary>
public sealed class RunWriterFuzzTests
{
    /// <summary>Raised horizontal glyphs bracket their show with text rise and reset. Vertical shows use advances instead and both retain marked content.</summary>
    [Test]
    public void TextRiseAndMarkedBoundaries() => Gen.Byte.Sample(static seed =>
    {
        var font = PdfFontSource.OpenOrThrow(TestFont.Create());
        foreach (var mode in Enum.GetValues<PdfWritingMode>())
        {
            var context = new RunContext(new PdfDocumentBuilder(), font, new(font.GlyphCount, null), mode);
            var glyph = font.GetGlyph('A');
            var scale = seed + 1;
            PdfShapedGlyph[] glyphs = [new(glyph, 0, 1, 1, 1), new(-1, 1, 0, 0, 0), new(glyph, sizeof(ushort), 1, 0, 0)];
            var content = default(PdfContentBuilder);
            try
            {
                RunWriter.WriteWhole(ref content, context, "abc", glyphs, scale);
                var bytes = content.WrittenSpan;
                if (bytes.Count("BDC"u8) != 1 || bytes.Count("EMC"u8) != 1 || bytes.IndexOf("ActualText"u8) < 0 || bytes.Count(" Ts"u8) != (mode == PdfWritingMode.Horizontal ? sizeof(ushort) : 0))
                {
                    return false;
                }

                var before = bytes.Length;
                List<ClusterGroup> groups = [new(0, 0, 0, 0, false), new(1, 1, 1, 1, false), new(sizeof(ushort), 1, sizeof(ushort), 1, true)];
                RunWriter.Write(ref content, context, "abc", glyphs, groups, scale);
                var rest = content.WrittenSpan[before..];
                if (rest.Count(" TJ"u8) != sizeof(ushort) || rest.Count("ActualText"u8) != 1 || rest.Count("EMC"u8) != 1)
                {
                    return false;
                }
            }
            finally
            {
                content.Dispose();
            }
        }

        return true;
    });
}
