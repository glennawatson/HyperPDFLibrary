// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.IO;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Graphics;
using static HyperPdfLibrary.Tests.Graphics.FixTestHelpers;
using static HyperPdfLibrary.Tests.Graphics.IccTestProfileBuilder;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks name resolution, default-space overrides and special colour space array parsing.</summary>
public sealed class ColorSpaceParserFuzzTests
{
    /// <summary>The lightness axis runs from zero to one hundred.</summary>
    private const float MaximumLightness = 100;

    /// <summary>Default PDF ranges for L*, a* and b*.</summary>
    private static readonly float[] LabRanges = [0, MaximumLightness, sbyte.MinValue, sbyte.MaxValue, sbyte.MinValue, sbyte.MaxValue];

    /// <summary>Explicit unit ranges for three channels.</summary>
    private static readonly float[] UnitRanges = [0, 1, 0, 1, 0, 1];

    /// <summary>The PDF/A sRGB profile keeps the byte values of all three channels, while Lab retains its signed component ranges.</summary>
    [Test]
    public void SrgbAndLabHonorTheirEncodedRanges() => Gen.Byte.Sample(static sample =>
    {
        const int channels = 3;
        var dictionary = Dictionary(KnownName.N, PdfValue.FromInteger(channels));
        var family = Name(KnownName.ICCBased);
        var standard = FixTestHelpers.Array(family, PdfValue.FromStream(new(dictionary, PdfASrgbProfile.GetBytes())));
        var srgb = ColorSpaceParser.Parse(standard, null, 0);
        var pixel = new byte[sizeof(uint)];
        srgb!.ConvertRow([sample, 1, (byte)~sample], pixel, 1);
        if (!pixel.SequenceEqual(Bgra(sample, 1, (byte)~sample)))
        {
            return false;
        }

        var data = Profile(Version4, "Lab ", "Lab ", new Tag("A2B0", Lut8(channels, sizeof(short), static p => p)));
        var lab = FixTestHelpers.Array(family, PdfValue.FromStream(new(dictionary, data)));
        var defaults = ColorSpaceParser.Parse(lab, null, 0)!.GetDefaultDecode(PdfColorSpace.ByteBits);
        dictionary.Set(KnownName.Range, Numbers(0, 1, 0, 1, 0, 1));
        var range = ColorSpaceParser.Parse(lab, null, 0)!.GetDefaultDecode(PdfColorSpace.ByteBits);
        using var store = Store();
        var resources = new PdfDictionary(store);
        return defaults.SequenceEqual(LabRanges) && range.SequenceEqual(UnitRanges)
            && ColorSpaceParser.Parse(FixTestHelpers.Array(Name(KnownName.Lab)), null, 0) is LabColorSpace
            && ColorSpaceParser.Parse(PdfValue.FromName(default), resources, 0) is null
            && ColorSpaceParser.Parse(FixTestHelpers.Array(Name(KnownName.Page)), resources, 0) is null;
    });

    /// <summary>Indexed streams and strings yield the same palette and a damaged stream yields black entries.</summary>
    [Test]
    public void PaletteSourcesAgree() => Gen.Byte.Sample(static ink =>
    {
        var gray = Name(KnownName.DeviceGray);
        var indexed = Name(KnownName.Indexed);
        var pattern = Name(KnownName.Pattern);
        using var damaged = new InvalidDataReadStream([ink]);
        using var file = new StreamPdfByteSource(damaged);
        var sources = new[] { PdfValue.FromString([ink]), PdfValue.FromStream(new(new(null), [ink])), PdfValue.FromStream(new(new(null), file, 0, 1, default, false)) };
        for (var i = 0; i < sources.Length; i++)
        {
            var palette = FixTestHelpers.Array(i == 0 ? indexed : Name(KnownName.I), gray, PdfValue.FromInteger(0), sources[i]);
            var space = ColorSpaceParser.Parse(palette, null, 0);
            if (space is not IndexedColorSpace || ColorSpaceParser.Parse(FixTestHelpers.Array(indexed, palette), null, 0) is not null)
            {
                return false;
            }

            var bgra = new byte[sizeof(uint)];
            space.ConvertRow([ink], bgra, 1);
            var expected = i == sources.Length - 1 ? (byte)0 : ink;
            if (!bgra.SequenceEqual(Bgra(expected, expected, expected)))
            {
                return false;
            }
        }

        return ColorSpaceParser.Parse(FixTestHelpers.Array(indexed, pattern), null, 0) is null && ColorSpaceParser.Parse(FixTestHelpers.Array(indexed), null, 0) is null
            && ReferenceEquals(ColorSpaceParser.Parse(FixTestHelpers.Array(pattern), null, 0), PatternColorSpace.Colored);
    });

    /// <summary>ICC dictionaries select a matching alternate, whether or not the component count is declared.</summary>
    [Test]
    public void IccAlternatesMatchComponents() => Gen.Byte.Sample(static level =>
    {
        var family = Name(KnownName.ICCBased);
        foreach (var n in new[] { -1, 0, 1, 0x03, sizeof(uint), 0x05, byte.MaxValue })
        {
            var dictionary = Dictionary(KnownName.N, PdfValue.FromInteger(n));
            var value = FixTestHelpers.Array(family, PdfValue.FromDictionary(dictionary));
            foreach (var alternate in new[] { KnownName.Pattern, KnownName.DeviceGray, KnownName.DeviceRGB, KnownName.DeviceCMYK, KnownName.CalRGB })
            {
                var source = alternate == KnownName.CalRGB ? FixTestHelpers.Array(Name(alternate)) : Name(alternate);
                dictionary.Set(KnownName.Alternate, source);
                var candidate = ColorSpaceParser.Parse(source, null, 0)!;
                var fallback = n is 1 or 0x03 or sizeof(uint) ? PdfColorSpace.FromComponents(n) : null;
                var expected = candidate.Kind != PdfColorSpaceKind.Pattern && (n <= 0 || candidate.Components == n) ? candidate : fallback;
                var result = ColorSpaceParser.Parse(value, null, 0) as IccBasedColorSpace;
                if (result?.Alternate?.Kind != expected?.Kind)
                {
                    return false;
                }

                if (result is not null && (!ReferenceEquals(result, result.ForRendering(IccRendering.Default))
                    || !PdfColorSpaceFuzzTests.RowMatches(result, Enumerable.Repeat(level, result.Components).ToArray())))
                {
                    return false;
                }
            }
        }

        return ColorSpaceParser.Parse(FixTestHelpers.Array(family), null, 0) is null;
    });

    /// <summary>A wide ICC stream without a device alternate uses its own transform and rejects a mismatched channel declaration.</summary>
    [Test]
    public void WideProfileSuppliesItsOwnRange() => Gen.Byte.Sample(static ink =>
    {
        const int channels = 5;
        var profile = Profile(Version2, "5CLR", "Lab ", new Tag("A2B0", Lut8(channels, sizeof(ushort), static p => [p[0], p[1], p[^1]])));
        var dictionary = Dictionary(KnownName.N, PdfValue.FromInteger(channels));
        var value = FixTestHelpers.Array(Name(KnownName.ICCBased), PdfValue.FromStream(new(dictionary, profile)));
        var space = ColorSpaceParser.Parse(value, null, 0);
        if (space is not IccBasedColorSpace { Alternate: null, Components: channels } || !PdfColorSpaceFuzzTests.RowMatches(space, [ink, ink, ink, ink, ink]))
        {
            return false;
        }

        foreach (var n in new[] { 0, sizeof(ushort), byte.MaxValue })
        {
            dictionary.Set(KnownName.N, PdfValue.FromInteger(n));
            if (ColorSpaceParser.Parse(value, null, 0) is not null)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Device aliases agree with their full names. Defaults cannot recurse or change the number of components.</summary>
    [Test]
    public void DeviceNamesAndDefaults() => Gen.Byte.Sample(static seed =>
    {
        using var store = Store();
        var resources = new PdfDictionary(store);
        var alias = store.Names.Intern($"PageInk{seed}");
        var gray = Name(KnownName.DeviceGray);
        var rgb = Name(KnownName.DeviceRGB);
        var cmyk = Name(KnownName.DeviceCMYK);
        var user = PdfValue.FromName(alias);
        resources.Add(KnownName.Type, gray);
        resources.Add(alias, user);
        if (ColorSpaceParser.Parse(user, resources, 0) is not null || ColorSpaceParser.Parse(default, resources, 0) is not null
            || ColorSpaceParser.Parse(FixTestHelpers.Array(), resources, 0) is not null)
        {
            return false;
        }

        resources.Set(alias, gray);
        var key = store.Names.Intern("DefaultGray");
        var cal = FixTestHelpers.Array(Name(KnownName.CalGray), PdfValue.FromDictionary(new(null)));
        resources.Add(key, cal);
        if (PdfColorSpace.Parse(user, resources).Kind != PdfColorSpaceKind.CalGray || ColorSpaceParser.ParseDefault(gray, resources, null) != PdfColorSpace.DeviceGray)
        {
            return false;
        }

        foreach (var wrong in new[] { rgb, FixTestHelpers.Array(Name(KnownName.Pattern), gray) })
        {
            resources.Set(key, wrong);
            if (!ReferenceEquals(PdfColorSpace.Parse(Name(KnownName.G), resources), PdfColorSpace.DeviceGray))
            {
                return false;
            }
        }

        return ReferenceEquals(PdfColorSpace.Parse(Name(KnownName.RGB), resources), PdfColorSpace.Parse(rgb, resources))
            && ReferenceEquals(PdfColorSpace.Parse(Name(KnownName.CMYK), resources), PdfColorSpace.Parse(cmyk, resources))
            && ReferenceEquals(PdfColorSpace.Parse(Name(KnownName.Pattern), resources), PatternColorSpace.Colored)
            && ReferenceEquals(PdfColorSpace.Parse(FixTestHelpers.Array(gray), resources), PdfColorSpace.DeviceGray);
    });

    /// <summary>Colorant names are read in order; only an all-None list paints nothing. Invalid tint spaces fall back to gray.</summary>
    [Test]
    public void SpotArraysRetainNames() => Gen.Byte.Sample(static seed =>
    {
        using var store = Store();
        var none = PdfValue.FromName(store.Names.Intern("None"));
        var spelling = $"Coating{seed}";
        var spot = PdfValue.FromName(store.Names.Intern(spelling));
        var d = Name(KnownName.DeviceN);
        var sep = Name(KnownName.Separation);
        var gray = Name(KnownName.DeviceGray);
        var pattern = Name(KnownName.Pattern);
        var onlyNone = FixTestHelpers.Array(store, none, none);
        var mixed = FixTestHelpers.Array(store, none, spot);
        var separated = PdfColorSpace.Parse(FixTestHelpers.Array(store, sep, none, gray), null);
        var combined = PdfColorSpace.Parse(FixTestHelpers.Array(store, d, mixed, pattern), null);
        var unnamed = PdfColorSpace.Parse(FixTestHelpers.Array(sep), null);
        var detached = PdfColorSpace.Parse(FixTestHelpers.Array(sep, spot, gray), null);
        return separated is SeparationColorSpace { PaintsNothing: true, ColorantNames: ["None"] }
            && detached.ColorantNames is [""]
            && combined is DeviceNColorSpace { Components: sizeof(ushort), PaintsNothing: false, ColorantNames: ["None", var actual] } && actual == spelling
            && unnamed.ColorantNames is [""] && !unnamed.PaintsNothing && PdfColorSpace.Parse(FixTestHelpers.Array(d, onlyNone), null).PaintsNothing
            && ColorSpaceParser.Parse(FixTestHelpers.Array(d), null, 0) is null && ColorSpaceParser.Parse(FixTestHelpers.Array(d, FixTestHelpers.Array()), null, 0) is null
            && ColorSpaceParser.Parse(FixTestHelpers.Array(d, FixTestHelpers.Array(Enumerable.Repeat(spot, PdfColorSpace.MaxComponents + 1).ToArray())), null, 0) is null;
    });
}
