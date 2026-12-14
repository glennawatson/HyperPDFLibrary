// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks named and default colour spaces in a page and a nested resource dictionary.</summary>
public sealed class PdfAResourcesFuzzTests
{
    /// <summary>A form's own colour space takes precedence; page entries fill missing named resources.</summary>
    [Test]
    public void AFormCanOverrideNamedAndDefaultResources() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (own, device, overrides) =>
        {
            var resource = overrides ? "/Spot /DeviceCMYK" : string.Empty;
            using var doc = StructureDocuments.Open($"/K << /ColorSpace << /Spot /DeviceRGB /DefaultGray /DeviceRGB >> >> /Resources << /ColorSpace << {resource} /DefaultGray /DeviceCMYK >> >>");
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA4, budget.Token));
            var scope = new PdfAColourResourceScope(doc.Catalog.GetDictionary(KnownName.K), own ? doc.Catalog.GetDictionary(KnownName.Resources) : null);
            var spot = state.Store.Names.Intern("Spot"u8);
            var space = PdfAResources.ColourSpace(state, scope, device ? KnownName.DeviceGray : spot);
            var found = PdfAResources.Find(state, scope, KnownName.ColorSpace, spot);
            var expected = own && (overrides || device) ? KnownName.DeviceCMYK : KnownName.DeviceRGB;
            return space is { } selected && PdfAColourSpaceParsing.Family(selected) == expected && selected.WasDefault == device
                && found.Raw.AsName().ToKnownName() == (own && overrides ? KnownName.DeviceCMYK : KnownName.DeviceRGB);
        });
}
