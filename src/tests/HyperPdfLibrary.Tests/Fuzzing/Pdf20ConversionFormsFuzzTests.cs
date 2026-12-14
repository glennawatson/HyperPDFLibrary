// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Pdf20;
using HyperPdfLibrary.Tests.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks saved appearances when a hybrid form drops the layout supplied by XFA.</summary>
public sealed class Pdf20ConversionFormsFuzzTests
{
    /// <summary>The number of generated widget combinations.</summary>
    private const int Samples = 24;

    /// <summary>Only unsigned signature widgets may be left without a saved appearance after removing XFA.</summary>
    [Test]
    public void MissingNormalAppearanceIsReportedForTextFields() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Byte).Sample(
            static (signature, saved, draw, value) =>
            {
                var pdf = new RenderTestPdf(1, 1);
                var stream = pdf.AddStream("/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources <<>>", "0 g 0 0 1 1 re f");
                var missing = draw ? "/AP << >>" : string.Empty;
                var appearance = saved ? $"/AP << /N {stream} 0 R >>" : missing;
                var widget = pdf.AddObject($"<< /Type /Annot /Subtype /Widget /FT /{(signature ? "Sig" : "Tx")} /T (Field{value}) /Rect [0 0 1 1] {appearance} >>");
                var xfa = pdf.AddStream(string.Empty, "<xdp/>");
                pdf.PageEntries = $"/Annots [{widget} 0 R]";
                pdf.CatalogEntries = $"/AcroForm << /Fields [{widget} 0 R] /XFA {xfa} 0 R >>";
                using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
                var form = new PdfForm(document);
                if (Pdf20ConversionForms.HasAppearance(form, 0, 1) || Pdf20ConversionForms.HasAppearance(form, 0, 0) != saved)
                {
                    return false;
                }

                var session = new Pdf20ConversionSession(document, CancellationToken.None);
                if (draw)
                {
                    Pdf20ConversionForms.DrawAppearances(session);
                }

                var hasAppearance = Pdf20ConversionForms.HasAppearance(form, 0, 0);
                var catalog = document.Catalog.Clone();
                return Pdf20ConversionForms.Apply(session, catalog) && session.HasProblems == (!signature && !hasAppearance)
                    && catalog.GetDictionary(KnownName.AcroForm)?.ContainsKey(KnownName.XFA) == false;
            },
            iter: Samples);
}
