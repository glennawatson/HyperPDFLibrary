// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the settings attached to an ICCBased colour-space visit and the identity of a reused CMYK profile.</summary>
public sealed class PdfAColourChecksFuzzTests
{
    /// <summary>Neither calibrated families nor unknown families consume a device space or an ICC profile.</summary>
    [Test]
    public void CalibratedAndUnknownFamiliesDoNotUseADeviceIntent() =>
        Gen.OneOf(KnownName.CalGray, KnownName.CalRGB, KnownName.Lab, KnownName.None, KnownName.RGB).Sample(static family =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var array = new PdfArray(doc.Objects, [PdfValue.FromName(family), PdfValue.FromDictionary(new(doc.Objects))]);
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
            PdfAColourChecks.Visit(state, new PdfAColourSpace(PdfValue.FromArray(array), default, null, false));
            return state.Visited.Count == 0 && state.Context.FailureOf(PdfARule.DeviceRgb) is null;
        });

    /// <summary>Each uncalibrated device family needs an output intent. Its finding names the device family that was used.</summary>
    [Test]
    public void DeviceFamiliesAreReportedSeparately() =>
        Gen.OneOf(KnownName.DeviceGray, KnownName.DeviceRGB, KnownName.DeviceCMYK).Sample(static family =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
            PdfAColourChecks.Visit(state, new PdfAColourSpace(PdfValue.FromName(family), default, null, false));
            return (state.Context.FailureOf(PdfARule.DeviceGray) is not null) == (family == KnownName.DeviceGray)
                && (state.Context.FailureOf(PdfARule.DeviceRgb) is not null) == (family == KnownName.DeviceRGB)
                && (state.Context.FailureOf(PdfARule.DeviceCmyk) is not null) == (family == KnownName.DeviceCMYK);
        });

    /// <summary>A direct ICC profile has no object number, so a matching blending profile must be recognized from its data.</summary>
    [Test]
    public void DirectIccStreamsAreComparedByContent() =>
        Gen.Byte.Sample(static value =>
        {
            const int components = 4;
            using var doc = StructureDocuments.Open(string.Empty);
            var profile = new PdfStream(new(doc.Objects), [value]);
            profile.Dictionary.Set(KnownName.N, PdfValue.FromInteger(components));
            var array = new PdfArray(doc.Objects, [PdfValue.FromName(KnownName.ICCBased), PdfValue.FromStream(profile)]);
            var space = new PdfAColourSpace(PdfValue.FromArray(array), default, null, false);
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA4, budget.Token)) { CurrentBlendingSpace = space };
            PdfAColourChecks.Visit(state, space);
            return state.Context.FailureOf(PdfARule.IccCmykOverprintProfile)?.Count == 1;
        });

    /// <summary>An indirect space is visited once. A shading pattern is painted only when a content frame is present.</summary>
    [Test]
    public void NestedColourFamiliesVisitTheirDeviceBase() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("indexed", "deviceN", "pattern", "array")),
            Gen.Const(shape.Flag()))).Sample(static (kind, painting) =>
        {
            var definition = kind switch
            {
                "indexed" => "[/Indexed /DeviceRGB 0 <ffffff>]",
                "deviceN" => "[/DeviceN [/Spot] /DeviceRGB null]",
                "pattern" => "<< /PatternType 2 /Shading << /ColorSpace /DeviceRGB >> >>",
                _ => "[/Pattern /DeviceRGB]",
            };
            using var doc = StructureDocuments.Open("/K 4 0 R", definition);
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
            var space = PdfAColourSpaceParsing.Parse(state, doc.Catalog.GetRaw(KnownName.K), null, false);
            var use = new PdfAColourUse(0, false, painting ? default(PdfAContentFrame) : null);
            PdfAColourChecks.Visit(state, space, use);
            PdfAColourChecks.Visit(state, space, use);
            return (state.Context.FailureOf(PdfARule.DeviceRgb)?.Count ?? 0) == (kind is "indexed" or "deviceN" || (kind == "pattern" && painting) ? 1 : 0);
        });

    /// <summary>Only four-component profiles trigger the overprint checks. A second visit in the same mode does not count twice.</summary>
    [Test]
    public void CmykOverprintIsCheckedPerUse() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("4", "3", "null", "missing")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (components, overprint, mode, indirect, modern) =>
            {
                using var doc = StructureDocuments.Open("/K 4 0 R", "[/ICCBased 5 0 R]", components == "missing" ? "null" : $"<< /N {components} /Length 1 >>\nstream\nx\nendstream");
                using var budget = FuzzInputs.Budget();
                var state = new PdfAColourState(new(doc, modern ? PdfALevel.PdfA4 : PdfALevel.PdfA1B, budget.Token));
                var raw = indirect ? doc.Catalog.GetRaw(KnownName.K) : doc.Catalog.Get(KnownName.K);
                var space = PdfAColourSpaceParsing.Parse(state, raw, null, false);
                var use = new PdfAColourUse(mode ? 1 : 0, overprint, null);
                state.CurrentBlendingSpace = space;
                PdfAColourChecks.Visit(state, space, use);
                PdfAColourChecks.Visit(state, space, use);
                return (state.Context.FailureOf(PdfARule.IccCmykOverprintMode)?.Count ?? 0) == (components == "4" && overprint && mode ? 1 : 0)
                    && (state.Context.FailureOf(PdfARule.IccCmykOverprintProfile)?.Count ?? 0) == (modern && components == "4" ? 1 : 0);
            },
            iter: FuzzInputs.CombinedCases);

    /// <summary>Reusing a destination or blending profile can be shown by the object number or by an equivalent decoded profile.</summary>
    [Test]
    public void ProfileIdentityDoesNotDependOnReferenceEquality() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("blend", "output", "neither")),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(
            static (source, sameId, matching, broken, indirect) =>
            {
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                var state = new PdfAColourState(new(doc, PdfALevel.PdfA4, budget.Token));
                byte[] candidate = [1];
                var identity = PdfAIccProfiles.Identity(candidate);
                byte[] bytes = broken ? [0xFF, 0xFF, 0xFF, 0xFF] : [matching ? (byte)1 : (byte)0];
                var stream = new PdfStream(new(doc.Objects), bytes);
                var value = PdfValue.FromStream(stream);
                var id = StoreEditing.Add(doc.Objects, value);
                if (source == "blend")
                {
                    var raw = indirect ? PdfValue.FromReference(id) : value;
                    state.CurrentBlendingSpace = new(PdfValue.FromArray(new(doc.Objects, [PdfValue.FromName(KnownName.ICCBased), raw])), default, null, false);
                }
                else if (source == "output")
                {
                    state.OutputProfile = stream;
                    state.OutputProfileId = indirect ? id : default;
                }
                else
                {
                    state.CurrentBlendingSpace = new(PdfValue.FromName(KnownName.DeviceGray), default, null, false);
                }

                PdfAColourChecks.CheckProfileReuse(state, null, default);
                PdfAColourChecks.CheckProfileReuse(state, identity, sameId ? id : default);
                return (state.Context.FailureOf(PdfARule.IccCmykOverprintProfile) is not null) == (source != "neither" && ((sameId && indirect) || (!broken && matching)));
            },
            iter: FuzzInputs.CombinedCases);
}
