// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks inline image filter chains, colour spaces and their abbreviated keys.</summary>
public sealed class PdfAConversionInlineImagesFuzzTests
{
    /// <summary>The short key wins when both forms occur. A forbidden filter anywhere in a chain counts once per image.</summary>
    [Test]
    public void AbbreviationsAndFilterChainsProduceTheSameFacts() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.OneOf("/LZW", "/LZWDecode", "/Crypt", "[/Fl /Crypt]", "[/Fl /AHx]", "null"), Gen.OneOf("/RGB", "[/Indexed /DeviceCMYK 0 (x)]", "null"))
            .Sample(static (abbreviated, smooth, filter, space) =>
            {
                var flag = smooth ? "true" : "false";
                var source = abbreviated ? $"/CS {space} /I {flag} /F {filter}" : $"/ColorSpace {space} /Interpolate {flag} /Filter {filter}";
                using var doc = StructureDocuments.Open(source);
                var facts = new PdfAConversionFacts();
                PdfAConversionInlineImages.Mark(doc.Objects, doc.Catalog, default, facts);
                return facts.UsesRgb == (space == "/RGB") && facts.UsesCmyk == space.StartsWith('[') && !facts.UsesGray && facts.InlineInterpolated == (smooth ? 1 : 0)
                    && facts.InlineForbiddenFilters == (filter.Contains("LZW", StringComparison.Ordinal) || filter.Contains("Crypt", StringComparison.Ordinal) ? 1 : 0);
            });
}
