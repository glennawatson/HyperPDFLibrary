// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that the WTPDF font report preserves broken rules and caches them only while the document is unchanged.</summary>
public sealed class WtpdfFontScanFuzzTests
{
    /// <summary>A dictionary width different from the embedded width breaks clause 8.4.5.6, also when the report is read again.</summary>
    [Test]
    public void FontWidthsAreReportedForTheCurrentRevision()
    {
        var cases = PdfA1Cases.All().Where(static item => item.Rule == PdfARule.GlyphWidth).ToArray();
        Gen.Select(Gen.OneOf(cases), Gen.Bool, Gen.Int).Sample(static (sample, edit, number) =>
        {
            using var document = PdfDocumentReader.Open(sample.File, null);
            using var budget = FuzzInputs.Budget();
            List<PdfWtpdfFinding> original = [];
            WtpdfFontScan.Run(document, original, budget.Token);
            var cached = document.State.WtpdfFonts;
            if (edit)
            {
                _ = StoreEditing.Add(document.Objects, PdfValue.FromInteger(number));
            }

            List<PdfWtpdfFinding> repeated = [];
            WtpdfFontScan.Run(document, repeated, budget.Token);
            return original.Exists(static f => f.Clause == "8.4.5.6") == sample.Fails && original.SequenceEqual(repeated)
                && ReferenceEquals(cached, document.State.WtpdfFonts) != edit;
        });
    }
}
