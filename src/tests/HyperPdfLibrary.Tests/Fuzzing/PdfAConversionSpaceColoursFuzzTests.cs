// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which names in PDF objects mean that a document uses an uncalibrated device colour space.</summary>
public sealed class PdfAConversionSpaceColoursFuzzTests
{
    /// <summary>Device names in arrays count only at the base or alternate position. Default resource names do not themselves imply use.</summary>
    [Test]
    public void AlternateSpacesAndOrdinaryResourceNamesCount() =>
        Gen.Select(Gen.OneOf("/Separation /Ink", "/DeviceN [/Ink]", "/Indexed", "/Pattern", "/CalRGB"), Gen.Bool, Gen.Bool, Gen.Bool)
            .Sample(static (family, ordinary, direct, deep) =>
            {
                using var doc = StructureDocuments.Open($"/K [{family} /DeviceGray] /ColorSpace {(direct ? "/DeviceCMYK" : $"<< /{(ordinary ? "Used" : "DefaultRGB")} /DeviceRGB /Unusable 1 >>")}");
                var facts = new PdfAConversionFacts();
                PdfAConversionSpaceColours.Mark(doc.Objects, PdfValue.FromDictionary(doc.Catalog), facts, deep ? PdfLimits.MaxNesting + 1 : 0);
                return facts.UsesGray == (!deep && family != "/CalRGB") && facts.UsesCmyk == (!deep && direct) && facts.UsesRgb == (!deep && !direct && ordinary);
            });
}
