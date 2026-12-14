// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the abbreviated and full dictionary keys that inline image programs accept.</summary>
public sealed class PdfAInlineImageChecksFuzzTests
{
    /// <summary>A false PDF boolean.</summary>
    private const string FalseValue = "false";

    /// <summary>Only the four inline colour space abbreviations change; other names pass through unchanged.</summary>
    [Test]
    public void UnabbreviatedNamesAreUnchanged() =>
        Gen.Enum<KnownName>().Where(static name => name is not (KnownName.G or KnownName.RGB or KnownName.CMYK or KnownName.I)).Sample(static name =>
            PdfAInlineImageChecks.Expand(PdfName.FromKnownName(name)) == PdfName.FromKnownName(name));

    /// <summary>An image mask is painted even in an uncoloured pattern, whether it uses the full key or its abbreviation.</summary>
    [Test]
    public void InterpolationAppliesToStencilMasksInBothSpellings() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (abbreviated, mask, colours, interpolate) =>
        {
            var entries = $"/{(abbreviated ? "IM" : "ImageMask")} {(mask ? "true" : FalseValue)} /{(abbreviated ? "I" : "Interpolate")} {(interpolate ? "true" : FalseValue)} /CS /RGB /BPC 8";
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
            var frame = new PdfAContentFrame(default, default(PdfAColourPaintState) with { ProcessColour = colours }, default);
            PdfAInlineImageChecks.Visit(state, Encoding.ASCII.GetBytes(entries), frame);
            return (state.Context.FailureOf(PdfARule.ImageInterpolate) is not null) == (interpolate && (mask || colours));
        });

    /// <summary>Device abbreviations use an available default space. The name of a family needing parameters is not a complete space.</summary>
    [Test]
    public void InlineColourNamesRespectTheResourcesInScope() =>
        Gen.Select(Gen.OneOf(KnownName.G, KnownName.RGB, KnownName.CMYK, KnownName.I, KnownName.Pattern), Gen.Bool, Gen.OneOf("good", "bad", "none")).Sample(static (name, own, replacement) =>
        {
            var resource = replacement switch { "good" => "[/CalGray <<>>]", "bad" => FalseValue, _ => "null" };
            using var doc = StructureDocuments.Open($"/ColorSpace << /DefaultGray {resource} /DefaultRGB {resource} /DefaultCMYK {resource} >>");
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
            var result = PdfAInlineImageChecks.ColourSpace(state, PdfValue.FromName(name), new(own ? null : doc.Catalog, own ? doc.Catalog : null));
            var device = name is KnownName.G or KnownName.RGB or KnownName.CMYK;
            if (device && replacement == "good")
            {
                return result is { } found && PdfAColourSpaceParsing.Family(found) == KnownName.CalGray;
            }

            var expected = name switch { KnownName.G => KnownName.DeviceGray, KnownName.RGB => KnownName.DeviceRGB, KnownName.CMYK => KnownName.DeviceCMYK, _ => name };
            return result is { } space ? PdfAColourSpaceParsing.Family(space) == expected : name == KnownName.I || (device && replacement == "bad");
        });
}
