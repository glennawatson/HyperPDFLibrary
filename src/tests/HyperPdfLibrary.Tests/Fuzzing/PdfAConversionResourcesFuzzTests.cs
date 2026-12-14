// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which graphics resource entries a conversion removes and which stop it.</summary>
public sealed class PdfAConversionResourcesFuzzTests
{
    /// <summary>The object number of the generated resource.</summary>
    private const int ResourceNumber = 4;

    /// <summary>A single blend mode may be Compatible or a standard blend. Unknown rendering intents are removed independently.</summary>
    [Test]
    public void SingleBlendModesAndRenderingIntentsAreCheckedIndependently() =>
        Gen.Select(Gen.OneOf("Compatible", "Normal", "NoSuchBlend"), Gen.OneOf("RelativeColorimetric", "Perceptual", "Unknown")).Sample(static (mode, intent) =>
        {
            using var doc = StructureDocuments.Open($"/BM /{mode} /RI /{intent}");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
            var tally = new PdfAConversionResourceTally();
            var result = PdfAConversionResources.Fix(session, doc.Catalog, tally) ?? doc.Catalog;
            return result.ContainsKey(KnownName.RI) == (intent != "Unknown") && tally.UnknownBlendModes == (mode == "NoSuchBlend" ? 1 : 0);
        });

    /// <summary>A standard rendering intent is kept. Interpolation and alternate images are removed without changing the original dictionary.</summary>
    [Test]
    public void ImageCleanupRetainsTheRequestedComponentDepth() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Enum<PdfALevel>(), Gen.OneOf(string.Empty, "1", "2", "4", "8", "16", "7")).Sample(static (allowedIntent, smooth, level, bits) =>
        {
            var intent = allowedIntent ? "RelativeColorimetric" : "Other";
            var depth = bits.Length == 0 ? string.Empty : $"/BitsPerComponent {bits}";
            using var doc = StructureDocuments.Open(string.Empty, $"<< /Subtype /Image {depth} /Intent /{intent} /Alternates [] /Interpolate {(smooth ? "true" : "false")} >>");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, level, [], budget.Token);
            var original = StructureDocuments.Dictionary(doc, ResourceNumber);
            var tally = new PdfAConversionResourceTally();
            var copy = PdfAConversionResources.Fix(session, original, tally)!;
            var refused = bits == "7" || (bits == "16" && session.Part == PdfAClaim.Part1);
            return copy.ContainsKey(KnownName.Intent) == allowedIntent && copy.ContainsKey(KnownName.Interpolate) == !smooth
                && !copy.ContainsKey(KnownName.Alternates) && original.ContainsKey(KnownName.Alternates)
                && copy.Get(KnownName.BitsPerComponent).Equals(original.Get(KnownName.BitsPerComponent)) && tally.BadBitDepths == (refused ? 1 : 0);
        });

    /// <summary>A PostScript form is refused. Ordinary forms lose their PS and reference entries, and only device-specific transfer functions are removed.</summary>
    [Test]
    public void DeviceSettingsAreRemovedWithoutDiscardingPortableSettings() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (postScript, secondary, portable, threshold) =>
        {
            var form = postScript ? "PS" : "Form";
            var transfer = portable ? "Default" : "Identity";
            var blend = portable ? "[/Compatible /Normal]" : "[/Normal /Unknown]";
            var halftone = threshold ? PdfAConversionResourceTally.ThresholdHalftone : 0;
            var formEntries = $"/Subtype /{form} /Subtype2 /{(secondary ? "PS" : "Form")} /PS true /Ref << >>";
            using var doc = StructureDocuments.Open(string.Empty, $"<< {formEntries} /BM {blend} /HTP 0 /HTO 0 /TR true /TR2 /{transfer} /HalftoneType {halftone} /HalftoneName (printer) >>");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
            var tally = new PdfAConversionResourceTally();
            var copy = PdfAConversionResources.Fix(session, StructureDocuments.Dictionary(doc, ResourceNumber), tally)!;
            return tally.PostScript == (postScript || secondary ? 1 : 0) && tally.UnknownBlendModes == (portable ? 0 : 1)
                && tally.BadHalftones == (threshold ? 0 : 1) && copy.ContainsKey(KnownName.PS) == (postScript || secondary)
                && copy.ContainsKey(KnownName.Ref) == (postScript || secondary) && !copy.ContainsKey(KnownName.TR)
                && copy.ContainsKey(KnownName.TR2) == portable && !copy.ContainsKey(doc.Objects.Names.Intern("HalftoneName"u8));
        });
}
