// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks PDF/A resource substitution, colour-space families and the bounds on recursive lookups.</summary>
public sealed class PdfAColourSpaceParsingFuzzTests
{
    /// <summary>Array colour spaces retain their family; Indexed discards the default flag and obsolete CalCMYK resolves to DeviceCMYK.</summary>
    /// <param name="family">The first entry in a colour space array.</param>
    /// <param name="expected">The family to which it resolves.</param>
    [Test]
    [Arguments("CalGray", KnownName.CalGray)]
    [Arguments("CalRGB", KnownName.CalRGB)]
    [Arguments("Lab", KnownName.Lab)]
    [Arguments("ICCBased", KnownName.ICCBased)]
    [Arguments("Separation", KnownName.Separation)]
    [Arguments("DeviceN", KnownName.DeviceN)]
    [Arguments("Pattern", KnownName.Pattern)]
    [Arguments("Indexed", KnownName.Indexed)]
    [Arguments("CalCMYK", KnownName.DeviceCMYK)]
    [Arguments("Private", KnownName.None)]
    public void ArrayFamiliesRetainTheirIdentity(string family, KnownName expected) =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample((wasDefault, referenced) =>
        {
            using var doc = StructureDocuments.Open("/K 4 0 R", $"[/{family} /DeviceRGB]");
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
            var raw = referenced ? doc.Catalog.GetRaw(KnownName.K) : doc.Catalog.Get(KnownName.K);
            var parsed = PdfAColourSpaceParsing.Parse(state, raw, doc.Catalog, wasDefault);
            if (parsed is not { } space)
            {
                return expected == KnownName.None;
            }

            var baseSpace = PdfAColourSpaceParsing.Underlying(state, space);
            return PdfAColourSpaceParsing.Family(space) == expected && space.WasDefault == (wasDefault && expected != KnownName.Indexed)
                && space.Id.IsValid == (referenced && expected != KnownName.DeviceCMYK)
                && (baseSpace is { } found && PdfAColourSpaceParsing.Family(found) == KnownName.DeviceRGB) == (expected != KnownName.DeviceCMYK);
        });

    /// <summary>Device defaults are substituted once, while aliases can chain. Self-referencing aliases terminate without leaving depth state behind.</summary>
    [Test]
    public void DeviceDefaultsResolveOnlyOnce() =>
        Gen.Select(Gen.OneOf("DeviceGray", "DeviceRGB", "DeviceCMYK", "Pattern", "Missing", "Loop"), Gen.Bool, Gen.Bool)
            .Sample(static (name, configured, skipDefault) =>
            {
                var entries = configured ? "/DefaultGray [/CalGray << >>] /DefaultRGB [/CalRGB << >>] /DefaultCMYK [/Lab << >>]" : string.Empty;
                using var doc = StructureDocuments.Open($"/ColorSpace << {entries} /Alias /{name} /Loop /Loop >>");
                using var budget = FuzzInputs.Budget();
                var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
                var parsed = PdfAColourSpaceParsing.FromResources(state, doc.Catalog, doc.Objects.Names.Intern(name), skipDefault);
                var mapped = configured && !skipDefault;
                var expected = name switch
                {
                    "DeviceGray" => mapped ? KnownName.CalGray : KnownName.DeviceGray,
                    "DeviceRGB" => mapped ? KnownName.CalRGB : KnownName.DeviceRGB,
                    "DeviceCMYK" => mapped ? KnownName.Lab : KnownName.DeviceCMYK,
                    "Pattern" => KnownName.Pattern,
                    _ => KnownName.None,
                };
                return (parsed is { } current ? PdfAColourSpaceParsing.Family(current) : KnownName.None) == expected && state.Depth == 0;
            });

    /// <summary>Only tiling and shading dictionaries are pattern spaces. Empty arrays are not spaces, and a one-name array unwraps to the named space.</summary>
    [Test]
    public void PatternDictionariesAndSingleNamesAreDistinguished() =>
        Gen.OneOf("<< /PatternType 1 >>", "<< /PatternType 2 >>", "<< /PatternType 3 >>", "[]", "[/DeviceGray]", "0", "null").Sample(static value =>
        {
            using var doc = StructureDocuments.Open($"/K {value}");
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA4, budget.Token));
            var raw = doc.Catalog.Get(KnownName.K);
            var space = PdfAColourSpaceParsing.Parse(state, raw, null, false);
            var family = space is { } found ? PdfAColourSpaceParsing.Family(found) : KnownName.None;
            var pattern = value is "<< /PatternType 1 >>" or "<< /PatternType 2 >>";
            return (family == KnownName.Pattern) == pattern && (family == KnownName.DeviceGray) == (value == "[/DeviceGray]")
                && PdfAColourSpaceParsing.Family(new(PdfValue.Null, default, null, false)) == KnownName.None;
        });
}
