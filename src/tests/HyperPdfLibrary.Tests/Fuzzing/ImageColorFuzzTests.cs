// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which image colour spaces permit JPEG and which have exactly one sample per pixel.</summary>
public sealed class ImageColorFuzzTests
{
    /// <summary>The number of channels in an RGB image.</summary>
    private const int Rgb = 3;

    /// <summary>Only grey and RGB spaces can be recompressed as JPEG. Stencils override the component count.</summary>
    [Test]
    public void ColorSpaceAndStencilDecideThePermittedConversions() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Int[-1, Rgb + 1]).Sample(static (stencil, hasProfile, channels) =>
        {
            var dictionary = new PdfDictionary(null);
            dictionary.Set(KnownName.ImageMask, PdfValue.FromBoolean(stencil));
            var profile = new PdfDictionary(null);
            profile.Set(KnownName.N, PdfValue.FromInteger(channels));
            var icc = new PdfArray(null, [PdfValue.FromName(KnownName.ICCBased)]);
            if (hasProfile)
            {
                icc.Add(PdfValue.FromStream(new(profile, [])));
            }

            Space[] cases =
            [
                new(default, 0, false), new(PdfValue.FromArray(new(null)), 0, false),
                Named(KnownName.DeviceGray, 1, true), Named(KnownName.G, 1, true), Named(KnownName.CalGray, 0, true),
                Named(KnownName.DeviceRGB, Rgb, false), Named(KnownName.RGB, Rgb, false), Named(KnownName.DeviceCMYK, 0, false),
                Family(KnownName.CalGray, 1, true), Family(KnownName.CalRGB, Rgb, false), Family(KnownName.Indexed, 0, true),
                Family(KnownName.I, 0, true), Family(KnownName.Separation, 0, true), Family(KnownName.DeviceN, 0, false),
                new(PdfValue.FromArray(icc), hasProfile && channels is 1 or Rgb ? channels : 0, hasProfile && channels == 1),
            ];
            foreach (var item in cases)
            {
                dictionary.Set(KnownName.ColorSpace, item.Value);
                if (ImageColor.LossyComponents(dictionary) != item.JpegChannels || ImageColor.HasOneComponent(dictionary) != (stencil || item.Single))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Colour key ranges and preblended mask metadata each impose their own restriction on recoding.</summary>
    [Test]
    public void ColorKeyAndMatteAreIndependent() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (ranges, soft, matte) =>
        {
            var dictionary = new PdfDictionary(null);
            var alpha = new PdfDictionary(null);
            if (matte)
            {
                alpha.Set(KnownName.Matte, PdfValue.FromArray(new(null)));
            }

            var mask = PdfValue.FromStream(new(alpha, []));
            dictionary.Set(KnownName.Mask, ranges ? PdfValue.FromArray(new(null)) : mask);
            dictionary.Set(KnownName.SMask, soft ? mask : default);
            return ImageColor.HasColorKey(dictionary) == ranges && ImageColor.HasMatte(dictionary, OptimizerNames.Matte) == (soft && matte);
        });

    /// <summary>Describes a simple colour space.</summary>
    /// <param name="name">The PDF name.</param>
    /// <param name="channels">The component count allowed for JPEG.</param>
    /// <param name="single">Whether a pixel has one component.</param>
    /// <returns>The expected classification.</returns>
    private static Space Named(KnownName name, int channels, bool single) => new(PdfValue.FromName(name), channels, single);

    /// <summary>Describes an array colour space.</summary>
    /// <param name="name">The family name.</param>
    /// <param name="channels">The component count allowed for JPEG.</param>
    /// <param name="single">Whether a pixel has one component.</param>
    /// <returns>The expected classification.</returns>
    private static Space Family(KnownName name, int channels, bool single) => new(PdfValue.FromArray(new(null, [PdfValue.FromName(name)])), channels, single);

    /// <summary>Expected image properties for one colour space.</summary>
    /// <param name="Value">The colour space.</param>
    /// <param name="JpegChannels">The permitted JPEG channels, or zero if JPEG would change the colour space.</param>
    /// <param name="Single">Whether a pixel has one sample.</param>
    private sealed record Space(PdfValue Value, int JpegChannels, bool Single);
}
