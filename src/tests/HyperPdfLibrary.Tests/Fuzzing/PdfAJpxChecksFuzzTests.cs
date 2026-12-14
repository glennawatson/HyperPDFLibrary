// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF/A findings for independently varied JPEG 2000 header fields.</summary>
public sealed class PdfAJpxChecksFuzzTests
{
    /// <summary>The RGB component count.</summary>
    private const int Rgb = 3;

    /// <summary>The CMYK component count.</summary>
    private const int Cmyk = 4;

    /// <summary>The largest permitted precision.</summary>
    private const int MaxBits = 38;

    /// <summary>The prohibited CIEJab enumerated colour space.</summary>
    private const int Jab = 19;

    /// <summary>One malformed filter invalidates the entire filter list, even when JPXDecode occurs before it.</summary>
    [Test]
    public void OnlyAnAllNameFilterListCanSelectJpx() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (jpx, array, bad) =>
        {
            var name = jpx ? "/JPXDecode" : "/ASCIIHexDecode";
            var value = array ? $"[{name} {(bad ? "false" : "/FlateDecode")}]" : name;
            using var doc = StructureDocuments.Open($"/Filter {value}");
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
            return PdfAJpxChecks.IsJpx(state, doc.Catalog) == (jpx && !(array && bad));
        });

    /// <summary>An explicit PDF colour space overrides only the JP2 colour metadata. It does not waive channel or precision limits.</summary>
    [Test]
    public void PdfColourSpaceOverridesOnlyColourRules() =>
        Gen.Select(Gen.Int[0, Cmyk + 1], Gen.OneOf(0, 1, MaxBits, MaxBits + 1), Gen.Bool, Gen.Bool, Gen.Int[0, Cmyk], Gen.Int[0, Cmyk], Gen.Int[0, Cmyk], Gen.Bool)
            .Sample(static (channels, bits, variable, explicitSpace, specs, approximate, method, jab) =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
                var header = new PdfAJpxHeader(channels, bits, variable, specs, approximate, method, jab ? Jab : 0, null);
                PdfAJpxChecks.Check(state, header, explicitSpace);
                var context = state.Context;
                return (context.FailureOf(PdfARule.JpxChannels) is null) == (channels is 1 or Rgb or Cmyk)
                    && (context.FailureOf(PdfARule.JpxBitDepth) is null) == (!variable && bits is > 0 and <= MaxBits)
                    && (context.FailureOf(PdfARule.JpxEnumeratedColorSpace) is null) == (explicitSpace || !jab)
                    && (context.FailureOf(PdfARule.JpxColorSpecifications) is null) == (explicitSpace || specs == 1 || approximate == 1)
                    && (context.FailureOf(PdfARule.JpxColorMethod) is null) == (explicitSpace || method is >= 1 and <= Rgb);
            });
}
