// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how page and isolated form transparency groups establish a blending colour space.</summary>
public sealed class PdfATransparencyFuzzTests
{
    /// <summary>The RGB device space.</summary>
    private const string DeviceRgb = "DeviceRGB";

    /// <summary>The CMYK device space.</summary>
    private const string DeviceCmyk = "DeviceCMYK";

    /// <summary>The grey device space.</summary>
    private const string DeviceGray = "DeviceGray";

    /// <summary>The Lab colour space.</summary>
    private const string Lab = "Lab";

    /// <summary>An ICC colour space.</summary>
    private const string IccBased = "ICCBased";

    /// <summary>The colour component count in an RGB profile.</summary>
    private const int Rgb = 3;

    /// <summary>The colour component count in a CMYK profile.</summary>
    private const int Cmyk = 4;

    /// <summary>A grey form inherits calibrated grey or a one-channel ICC parent, but not a parent with other channels.</summary>
    [Test]
    public void GreyFormKeepsOnlyMatchingParentChannels() =>
        Gen.OneOf(1, Rgb, Cmyk).Sample(static count =>
        {
            using var doc = StructureDocuments.Open(
                "/P << /S /Transparency /CS [/CalGray << >>] >> /K << /I true /S /Transparency /CS /DeviceGray >> "
                    + "/V << /S /Transparency /CS [/ICCBased 4 0 R] >> /A << /S /Transparency /CS [/ICCBased null] >>",
                MiniPdf.Stream($"/N {count}", string.Empty));
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA4, budget.Token));
            var group = doc.Catalog.GetDictionary(KnownName.K);
            PdfATransparency.Enter(state, PdfATransparency.PageBlendingSpace(state, doc.Catalog.GetDictionary(KnownName.P)));
            var inheritsCalibrated = PdfATransparency.FormBlendingSpace(state, group) is null;
            PdfATransparency.Enter(state, PdfATransparency.PageBlendingSpace(state, doc.Catalog.GetDictionary(KnownName.V)));
            var inheritsIcc = PdfATransparency.FormBlendingSpace(state, group) is null;
            PdfATransparency.Enter(state, PdfATransparency.PageBlendingSpace(state, doc.Catalog.GetDictionary(KnownName.A)));
            return inheritsCalibrated && inheritsIcc == (count == 1) && PdfATransparency.FormBlendingSpace(state, group) is not null;
        });

    /// <summary>An isolated form's device space does not replace an equivalent calibrated or ICC blending space of its parent.</summary>
    [Test]
    public void IsolatedFormKeepsAnEquivalentParentSpace() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick(DeviceRgb, DeviceGray, DeviceCmyk, Lab)),
            Gen.Const(shape.Pick(IccBased, "CalRGB", Lab, "CalGray", "none")),
            Gen.Const(shape.Pick(-1, 1, Rgb, Cmyk)),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag())))
            .Sample(
                static (form, parent, components, isolated, transparent) =>
                {
                    var current = parent == IccBased ? "[/ICCBased 4 0 R]" : $"[/{parent} << >>]";
                    var own = form == Lab ? "[/Lab << >>]" : $"/{form}";
                    using var doc = StructureDocuments.Open(
                        $"/P << /S /Transparency /CS {current} >> /K << /I {(isolated ? "true" : "false")} /S /{(transparent ? "Transparency" : "Other")} /CS {own} >>",
                        components < 0 ? "true" : MiniPdf.Stream($"/N {components}", string.Empty));
                    using var budget = FuzzInputs.Budget();
                    var state = new PdfAColourState(new(doc, PdfALevel.PdfA4, budget.Token));
                    var previous = parent == "none" ? null : PdfATransparency.PageBlendingSpace(state, doc.Catalog.GetDictionary(KnownName.P));
                    PdfATransparency.Enter(state, previous);
                    var group = doc.Catalog.GetDictionary(KnownName.K);
                    var next = PdfATransparency.FormBlendingSpace(state, group);
                    var channelCount = form switch { DeviceRgb => Rgb, DeviceCmyk => Cmyk, DeviceGray => 1, _ => 0 };
                    var covered = (form == DeviceRgb && parent is "CalRGB" or Lab) || (form == DeviceGray && parent == "CalGray")
                        || (parent == IccBased && components == channelCount);
                    PdfATransparency.VisitGroupSpace(state, doc.Catalog.Get(KnownName.K), null);
                    PdfATransparency.VisitGroupSpace(state, PdfValue.Null, null);
                    return next.HasValue == (transparent && isolated && !covered) && PdfATransparency.PageBlendingSpace(state, group).HasValue == transparent
                        && PdfATransparency.FormBlendingSpace(state, null) is null && PdfATransparency.PageBlendingSpace(state, null) is null;
                },
                iter: FuzzInputs.CombinedCases);
}
