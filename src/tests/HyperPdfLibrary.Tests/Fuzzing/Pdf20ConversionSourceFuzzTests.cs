// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Pdf20;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Pdf20;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which document claims and permissions can survive a PDF 2.0 rewrite.</summary>
public sealed class Pdf20ConversionSourceFuzzTests
{
    /// <summary>The number of distinct combinations of claims and source metadata to sample.</summary>
    private const int Samples = 20;

    /// <summary>The older PDF/A claims require a PDF 1.x header regardless of the signature policy.</summary>
    [Test]
    public void RefusalIdentifiesOriginalArchiveStandard() =>
        Gen.Bool.Sample(
            static remove =>
            {
                foreach (var part in new[] { PdfAClaim.Part1, PdfAClaim.Part2, PdfAClaim.Part3 })
                {
                    using var document = PdfDocumentReader.Open(ConversionTestPdf.ClaimedHelveticaText(part, "B"), null);
                    var refusal = Pdf20ConversionSource.Check(document, new(remove, false));
                    if (refusal?.Result.Problems.Single() is not { Clause: "6.1.2" } note
                        || !note.Specification.StartsWith($"ISO 19005-{part}:", StringComparison.Ordinal))
                    {
                        return false;
                    }
                }

                return true;
            },
            iter: Samples);

    /// <summary>A nonempty PDF/X claim in XMP takes precedence over Info; PDF/X-6 accepts a PDF 2.0 header.</summary>
    [Test]
    public void PdfXVersionComesFromXmpThenInfo() =>
        Gen.Select(Gen.OneOf(string.Empty, "PDF/X-4", "PDF/X-6"), Gen.OneOf(string.Empty, "PDF/X-1a:2001", "PDF/X-6n"), Gen.Bool).Sample(
            static (infoVersion, xmpVersion, attach) =>
            {
                var pdf = ConformancePdf.Page();
                pdf.TrailerEntries = $"/Info << /GTS_PDFXVersion ({infoVersion}) >>";
                if (attach)
                {
                    ConformancePdf.AttachXmp(pdf, "xmlns:pdfxid=\"http://www.npes.org/pdfx/ns/id/\"", $"<pdfxid:GTS_PDFXVersion>{xmpVersion}</pdfxid:GTS_PDFXVersion>");
                }

                using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
                var refusal = Pdf20ConversionSource.Check(document, Pdf20ConversionOptions.Default);
                var version = attach && xmpVersion.Length != 0 ? xmpVersion : infoVersion;
                return version.Length == 0 || version.StartsWith("PDF/X-6", StringComparison.Ordinal)
                    ? refusal is null
                    : refusal?.Result.Problems.Single() is { Specification: "ISO 15930" } note && note.Description.Contains(version, StringComparison.Ordinal);
            },
            iter: Samples);

    /// <summary>Usage permissions are not certification signatures, but a mixed or unowned dictionary is not removable.</summary>
    [Test]
    public void UsageRightsDoNotMaskCertification() =>
        Gen.OneOf("UR", "UR3", "DocMDP").Sample(
            static key =>
            {
                using var document = PdfDocumentReader.Open(Pdf20TestPdf.Permissions(key), null);
                var permissions = document.Catalog.GetDictionary(KnownName.Perms)!;
                var certification = key == "DocMDP";
                var refused = Pdf20ConversionSource.Check(document, Pdf20ConversionOptions.Default);
                return Pdf20ConversionCatalog.HoldsOnlyUsageRights(permissions) != certification && (refused is not null) == certification
                    && !Pdf20ConversionCatalog.HoldsOnlyUsageRights(new(null));
            },
            iter: Samples);
}
