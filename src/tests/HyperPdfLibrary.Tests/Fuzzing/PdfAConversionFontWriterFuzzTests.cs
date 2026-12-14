// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Data;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the descriptor of the substitute written for each standard family.</summary>
public sealed class PdfAConversionFontWriterFuzzTests
{
    /// <summary>Monospacing, serifs and italics are independent flags in the embedded font's descriptor.</summary>
    [Test]
    public void DescriptorDescribesTheChosenFace() =>
        Gen.OneOf(StandardFont.CourierBold, StandardFont.TimesItalic, StandardFont.Helvetica).Sample(static standard =>
        {
            const int number = 4;
            var metrics = StandardFonts.Get(standard);
            using var document = StructureDocuments.Open("/Font 4 0 R", $"<< /Subtype /Type1 /BaseFont /{metrics.Name} >>");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(document, PdfALevel.PdfA2B, [], budget.Token);
            var error = PdfAConversionSubstitute.Embed(session, new(number, 0), StructureDocuments.Dictionary(document, number), ['A'], false);
            var descriptor = StructureDocuments.Dictionary(document, number).GetDictionary(KnownName.FontDescriptor);
            var flags = (FontFlags)(descriptor?.GetInt32(KnownName.Flags, 0) ?? 0);
            return error is null && (flags & FontFlags.Symbolic) != 0 && ((flags & FontFlags.FixedPitch) != 0) == (standard == StandardFont.CourierBold)
                && ((flags & FontFlags.Serif) != 0) == (standard == StandardFont.TimesItalic) && ((flags & FontFlags.Italic) != 0) == (standard == StandardFont.TimesItalic);
        });
}
