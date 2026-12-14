// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks image dictionaries reached in different roles and with different representations of their colour space.</summary>
public sealed class PdfAImageChecksFuzzTests
{
    /// <summary>The stencil image's bit-depth rule is distinct from the base image's. Reusing an indirect image or visiting an alternate does not change its role.</summary>
    [Test]
    public void StencilMaskPrecisionIsIndependentOfBasePrecision() =>
        Gen.Select(Gen.OneOf("null", "1", "4"), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (maskDepth, firstPart, indirect, stencil) =>
        {
            var entries = $"/ColorSpace /DeviceGray /BitsPerComponent 16 /Mask 5 0 R /SMask 6 0 R /Alternates [false << /Image 6 0 R >>] /ImageMask {(stencil ? "true" : "false")}";
            using var doc = StructureDocuments.Open(
                "/K 4 0 R",
                MiniPdf.Stream(entries, string.Empty),
                MiniPdf.Stream($"/BitsPerComponent {maskDepth}", string.Empty),
                MiniPdf.Stream(string.Empty, string.Empty));
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, firstPart ? PdfALevel.PdfA1B : PdfALevel.PdfA2B, budget.Token));
            var linked = new PdfAResource(indirect ? doc.Catalog.GetRaw(KnownName.K) : doc.Catalog.Get(KnownName.K), null);
            PdfAImageChecks.VisitImage(state, linked, default);
            PdfAImageChecks.VisitImage(state, linked, default);
            return (state.Context.FailureOf(PdfARule.MaskBitsPerComponent)?.Count ?? 0) == (maskDepth == "4" ? 1 : 0)
                && (state.Context.FailureOf(PdfARule.ImageBitsPerComponentPdfA1) is not null) == firstPart
                && state.Context.FailureOf(PdfARule.ImageBitsPerComponent) is null && state.Context.FailureOf(PdfARule.ImageAlternates)?.Count == (indirect ? 1 : 1 + 1);
        });

    /// <summary>The JP2 header supplies the colour space only if the PDF did not supply a name or array.</summary>
    [Test]
    public void Jpeg2000HeaderAndPdfColourEntriesRemainIndependent() =>
        Gen.Select(Gen.OneOf("null", "/DeviceGray", "[/DeviceGray]", "[false]", "[/CalGray << >>]"), Gen.Bool).Sample(static (space, recognised) =>
        {
            // Signature, jp2h and an enumerated colr box, with no ihdr to supply a channel count.
            const string prefix = "0000000C6A5020200D0A870A000000176A7032680000000F636F6C72010000000000";
            using var doc = StructureDocuments.Open("/K 4 0 R", MiniPdf.Stream($"/Filter [/ASCIIHexDecode /JPXDecode] /ColorSpace {space}", $"{prefix}{(recognised ? "0C" : "FF")}>"));
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
            PdfAImageChecks.VisitImage(state, new(doc.Catalog.GetRaw(KnownName.K), null), default);
            return state.Context.FailureOf(PdfARule.JpxChannels)?.Count == 1 && state.Context.FailureOf(PdfARule.JpxColorSpecifications) is null;
        });
}
