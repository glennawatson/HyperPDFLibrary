// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Text;
using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Fonts;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks text show operators, replacement positioning and the restoration of the surrounding text state.</summary>
public sealed class PdfPageContentTextWriterFuzzTests
{
    /// <summary>The measured origin advance of a glyph in the test's text space.</summary>
    private const float Advance = 1;

    /// <summary>Deleting a glyph replaces its advance with a number, without dropping an existing kerning or changing the next code.</summary>
    [Test]
    public void DeletedCodesKeepTheirAdvance() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool).Sample(static (kern, delete, leading) =>
        {
            var text = new PdfTextObject { FontSize = 1, CodeBytes = "ab"u8.ToArray(), Text = "ab", TrailingKerning = kern };
            text.SetGlyphs([new('a', 0, 1, 0, 1, leading ? kern : 0, Advance, default, default), new('b', 1, 1, 1, 1, 0, Advance, default, default)]);
            if (delete)
            {
                text.Delete();
            }
            else
            {
                _ = text.RemoveGlyph(0);
            }

            var builder = default(PdfContentBuilder);
            try
            {
                PdfPageContentTextWriter.WriteShow(ref builder, text);
                var adjustment = (leading ? kern : 0) - PdfPageContentTextWriter.Thousandths;
                var trailing = kern == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" {kern}");
                var expected = delete
                    ? string.Create(CultureInfo.InvariantCulture, $"[{adjustment - PdfPageContentTextWriter.Thousandths + kern}] TJ\n")
                    : string.Create(CultureInfo.InvariantCulture, $"[{adjustment} (b){trailing}] TJ\n");
                return Encoding.ASCII.GetString(builder.WrittenSpan) == expected;
            }
            finally
            {
                builder.Dispose();
            }
        });

    /// <summary>A transformed show restores the original line matrix and selects the advance on the font's writing axis.</summary>
    [Test]
    public void PositionFollowsTheWritingAxis() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).Sample(static (vertical, zeroSize, extra) =>
        {
            using var font = new FontTestDocument(new() { Subtype = "Type0", Program = TestFont.Create(), CidEncoding = vertical ? "/Identity-V" : "/Identity-H" });
            var value = extra + 1;
            var text = new PdfTextObject { Font = font.Font, FontSize = zeroSize ? 0 : 1, PositionAfter = new(value, -value) };
            var builder = default(PdfContentBuilder);
            try
            {
                PdfPageContentTextWriter.WriteRestoreTextPosition(ref builder, text);
                const string matrix = "1 0 0 1 0 0 Tm\n";
                var adjustment = (vertical ? value : -value) * PdfPageContentTextWriter.Thousandths;
                var expected = zeroSize ? matrix : string.Create(CultureInfo.InvariantCulture, $"{matrix}[{adjustment}] TJ\n");
                var extreme = new PdfTextObject { Font = font.Font, FontSize = float.MaxValue };
                return Encoding.ASCII.GetString(builder.WrittenSpan) == expected
                    && Math.Abs(PdfPageContentTextWriter.ToAdjustment(extreme, float.MaxValue) + PdfPageContentTextWriter.Thousandths) < float.Epsilon;
            }
            finally
            {
                builder.Dispose();
            }
        });

    /// <summary>The two quote operators retain their side effects; opaque text is copied unchanged unless deleted.</summary>
    [Test]
    public void ShowPrefixAndOpaqueBytesSurviveEditing() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (quote, spaced, deleted) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var bytes = "(old) Tj"u8.ToArray();
            var state = new PdfPageContent(doc, null, null, null, Matrix3x2.Identity, bytes, 0);
            var op = quote ? ContentOperator.NextLineShowText : ContentOperator.ShowText;
            var text = new PdfTextObject { ShowOperator = spaced ? ContentOperator.SetSpacingNextLineShowText : op, SpacingOperandCharacter = 1, Matrix = quote ? default : Matrix3x2.Identity };
            text.Translate(1, 0);
            text.SetStrokePaint(PdfPaint.FromGray(1));
            text.SetFillPaint(PdfPaint.FromGray(1));
            var opaque = new PdfTextObject { IsOpaque = true, Source = new(0, bytes.Length) };
            if (deleted)
            {
                opaque.Delete();
            }

            var builder = default(PdfContentBuilder);
            try
            {
                PdfPageContentTextWriter.WriteText(state, ref builder, text);
                var shown = Encoding.ASCII.GetString(builder.WrittenSpan);
                var prefix = quote ? "T*\n" : string.Empty;
                var start = builder.Length;
                PdfPageContentTextWriter.WriteText(state, ref builder, opaque);
                return shown.StartsWith(spaced ? "0 Tw\n1 Tc\nT*\n" : prefix, StringComparison.Ordinal)
                    && shown.Contains("1 g\n1 G\n", StringComparison.Ordinal) && shown.EndsWith("0 g\n0 G\n", StringComparison.Ordinal)
                    && builder.WrittenSpan[start..].SequenceEqual(deleted ? default : "(old) Tj\n"u8);
            }
            finally
            {
                builder.Dispose();
            }
        });
}
