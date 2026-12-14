// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Conformance;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the difference between a conformance claim and an actual usable output profile.</summary>
public sealed class PdfDocumentOutputIntentRenderingFuzzTests
{
    /// <summary>A claim by itself supplies no profile. A usable intent is cached even when the file makes no claim.</summary>
    [Test]
    public void IntentAndClaimAreIndependent() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (claimed, profiled) =>
        {
            var pdf = ConformancePdf.Page();
            if (claimed)
            {
                ConformancePdf.Claim(pdf, 1, "B", null);
            }

            if (profiled)
            {
                ConformancePdf.Intent(pdf, ConformancePdf.PdfASubtype, ConformancePdf.CmykProfile(), ConformancePdf.CmykComponents);
            }

            using var doc = PdfDocumentReader.Open(pdf.ToBytes(), null);
            var cache = PdfDocumentOutputIntentRendering.GetOutputIntentRenderCache(doc);
            return PdfDocumentOutputIntentRendering.ClaimsPdfA(doc) == claimed && (cache is not null) == profiled
                && ReferenceEquals(cache, PdfDocumentOutputIntentRendering.GetOutputIntentRenderCache(doc)) && PdfDocumentOutputIntentRendering.ClaimsPdfA(doc) == claimed;
        });
}
