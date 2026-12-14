// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Graphics;
using static HyperPdfLibrary.Tests.Graphics.IccTestProfileBuilder;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the output-intent selection rules and profile conversion for each device family.</summary>
public sealed class OutputIntentColorsFuzzTests
{
    /// <summary>The first usable print or archive profile replaces only its own component family.</summary>
    [Test]
    public void UsableProfileReplacesMatchingDevice() => Gen.Byte.Sample(static ink =>
    {
        var gray = Profile(Version2, "GRAY", "XYZ ", new Tag("kTRC", GammaCurve(1)));
        var rgb = Profile(Version2, "RGB ", "Lab ", new Tag("A2B0", Lut8(PdfColorSpace.RgbComponents, sizeof(ushort), static x => x)));
        var cmyk = BlackPointCompensationTests.CmykProfile();
        foreach (var device in new[] { PdfColorSpace.DeviceGray, PdfColorSpace.DeviceRgb, PdfColorSpace.DeviceCmyk })
        {
            var profile = device.Components switch { 1 => gray, PdfColorSpace.RgbComponents => rgb, _ => cmyk };
            var stream = new PdfStream(new(null), profile);
            var intent = new PdfOutputIntent(device.Components == 1 ? "GTS_PDFX" : "GTS_PDFA1", null, null, null, null, device.Components, stream);
            PdfOutputIntent[] bad = [intent with { Subtype = string.Empty }, intent with { ComponentCount = -1 }, intent with { Profile = null },
                intent with { Profile = new(new(null), [ink]) }];
            if (!OutputIntentColors.Create(bad).IsEmpty)
            {
                throw new InvalidOperationException($"An invalid {device.Kind} intent was selected.");
            }

            var selected = OutputIntentColors.Create([.. bad, intent]);
            foreach (var other in new[] { PdfColorSpace.DeviceGray, PdfColorSpace.DeviceRgb, PdfColorSpace.DeviceCmyk })
            {
                if (other != device && !ReferenceEquals(selected.Map(other), other))
                {
                    return false;
                }
            }

            var space = selected.Map(device);
            var samples = Enumerable.Repeat(ink, device.Components).ToArray();
            var direct = BlackPointCompensationTests.IccSpace(profile, device.Components);
            var expected = new byte[sizeof(uint)];
            var converted = new byte[sizeof(uint)];
            var initial = new float[device.Components];
            var baseline = new float[device.Components];
            device.GetInitialColor(baseline);
            space.GetInitialColor(initial);
            direct.ConvertRow(samples, expected, 1);
            space.ConvertRow(samples, converted, 1);

            // ICC byte rows can use an interpolated lookup. Compare each conversion with the same path on the selected profile.
            var components = Array.ConvertAll(samples, static b => b / (float)byte.MaxValue);
            var profileRgb = new float[PdfColorSpace.RgbComponents];
            var mappedRgb = new float[PdfColorSpace.RgbComponents];
            direct.ToRgb(components, profileRgb);
            space.ToRgb(components, mappedRgb);
            if (selected.IsEmpty || space.Kind != PdfColorSpaceKind.IccBased || space.NamedKind != device.Kind || !initial.SequenceEqual(baseline)
                || !expected.SequenceEqual(converted) || !profileRgb.SequenceEqual(mappedRgb) || !ReferenceEquals(selected.Map(PatternColorSpace.Colored), PatternColorSpace.Colored))
            {
                throw new InvalidOperationException($"Intent {device.Kind}: empty={selected.IsEmpty}, kind={space.Kind}, named={space.NamedKind}, initial={initial.SequenceEqual(baseline)}, "
                    + $"expected={Convert.ToHexString(expected)}, converted={Convert.ToHexString(converted)}, scalar={profileRgb.SequenceEqual(mappedRgb)}.");
            }

            var relative = new IccRendering(IccIntent.Perceptual, false);
            var variant = space.ForRendering(relative);
            var color = ColorState.Resolve(space, components, IccRendering.Default);
            if (!ReferenceEquals(space.ForRendering(IccRendering.Default), space) || !ReferenceEquals(space.ForRendering(relative), variant)
                || color.Rerender(IccRendering.Default, relative) != ColorState.Resolve(space, components, relative))
            {
                throw new InvalidOperationException($"Intent {device.Kind}: default={ReferenceEquals(space.ForRendering(IccRendering.Default), space)}, "
                    + $"cached={ReferenceEquals(space.ForRendering(relative), variant)}, "
                    + $"fresh={ColorState.Resolve(space, components, relative).Rgb}, rerendered={color.Rerender(IccRendering.Default, relative).Rgb}.");
            }
        }

        return true;
    });
}
