// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that synchronous and asynchronous conformance reports interpret the same claims and output profiles.</summary>
public sealed class PdfDocumentConformanceFuzzTests
{
    /// <summary>The number of model documents in the check.</summary>
    private const int Samples = 32;

    /// <summary>Both reports classify profile channel counts and validate only recognised PDF/A levels.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task ClaimsAndProfilesAgreeAcrossReaders() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Int[0, ConformancePdf.CmykComponents])).SampleAsync(
            static async (claim, fourth, components) =>
            {
                var pdf = ConformancePdf.Page();
                if (claim)
                {
                    ConformancePdf.Claim(pdf, fourth ? PdfAClaim.Part4 : 1, fourth ? null : " b ", null);
                }

                ConformancePdf.Intent(pdf, ConformancePdf.PdfASubtype, ConformancePdf.CmykProfile(), components);
                using var budget = FuzzInputs.Budget();
                using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
                var report = await PdfDocumentConformance.GetConformanceAsync(document, budget.Token);
                var sync = Read(document, budget.Token);
                await Assert.That(report.HasXmp).IsEqualTo(claim);
                await Assert.That(report.PdfA).IsEqualTo(sync.PdfA);
                await Assert.That(report.PdfAValidation?.Level).IsEqualTo(sync.PdfAValidation?.Level);
                await Assert.That(report.PdfAValidation is not null).IsEqualTo(claim);
                var intent = report.OutputIntents.Single();
                await Assert.That(intent.HasProfile).IsTrue();
                const int rgb = 3;
                var color = components switch { 1 => "GRAY", rgb => "RGB", ConformancePdf.CmykComponents => "CMYK", _ => null };
                await Assert.That(intent.ProfileColorSpace).IsEqualTo(color);
            },
            iter: Samples);

    /// <summary>The Info version overrides XMP only when the Info entry contains nonblank text.</summary>
    [Test]
    public void PdfXPrefersANonblankInfoVersion() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (hasInfo, blank) =>
        {
            var pdf = ConformancePdf.Page();
            ConformancePdf.AttachXmp(pdf, "xmlns:xid=\"http://www.npes.org/pdfx/ns/id/\"", "<xid:GTS_PDFXVersion>PDF/X-4</xid:GTS_PDFXVersion>");
            using var document = PdfDocumentReader.Open(pdf.ToBytes(), null);
            if (hasInfo)
            {
                var info = new PdfDictionary(document.Objects);
                info.Set(document.Objects.Names.Intern("GTS_PDFXVersion"), PdfValue.FromString(blank ? " "u8.ToArray() : "PDF/X-1"u8.ToArray()));
                document.Objects.Trailer.Set(document.Objects.Names.Intern("Info"), PdfValue.FromDictionary(info));
            }

            return PdfDocumentConformance.GetConformance(document).PdfXVersion == (hasInfo && !blank ? "PDF/X-1" : "PDF/X-4");
        });

    /// <summary>Reads the synchronous report with the same token.</summary>
    /// <param name="document">The input.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The report.</returns>
    private static PdfConformanceReport Read(PdfDocument document, CancellationToken token) => PdfDocumentConformance.GetConformance(document, token);
}
