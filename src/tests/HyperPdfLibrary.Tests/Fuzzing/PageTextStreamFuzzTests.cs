// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.PageObjects;
using HyperPdfLibrary.Tests.PageObjects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that unmapped glyphs and deleted text never become searchable character sources.</summary>
public sealed class PageTextStreamFuzzTests
{
    /// <summary>Deleted glyphs vanish, unmapped glyphs produce a note, and each retained character points to its original glyph.</summary>
    [Test]
    public void ReportsOnlyUnmappedGlyphsThatRemain() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (code, omit) =>
        {
            using var doc = PdfDocumentReader.Open(PageObjectSamples.Page(string.Empty), null);
            var page = PdfPageContentReader.Read(doc, 0);
            var text = new PdfTextObject { Text = "x", CodeBytes = [code, code] };
            text.SetGlyphs([new(code, 0, 1, 0, 0, 0, 1, default, default), new(code, 1, 1, 0, 1, 0, 1, default, default)]);
            page.ObjectItems.Add(text);
            _ = text.RemoveGlyph(omit ? 1 : 0);
            var notes = new List<string>();
            var stream = PageTextStream.Read(page, true, notes);
            return stream.Text == (omit ? string.Empty : "x") && notes.Count == (omit ? 1 : 0) && stream.Sources.Count == stream.Text.Length
                && (omit || ReferenceEquals(stream.Sources[0].Text, text)) && Math.Abs(PageTextStream.ScaleOf(text) - 1) < float.Epsilon;
        });
}
