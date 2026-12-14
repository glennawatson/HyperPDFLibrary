// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Content;
using HyperPdfLibrary.Graphics;
using HyperPdfLibrary.Graphics.Colors;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the grayscale proof of named and process inks against the source components.</summary>
public sealed class ContentColorantsFuzzTests
{
    /// <summary>Proofing a process ink produces a neutral gray proportional to its coverage on paper.</summary>
    [Test]
    public void ProcessProofsHaveEqualChannels() =>
        Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (red, green, blue) =>
        {
            var max = Math.Max(red, Math.Max(green, blue));
            var rgb = ColorState.Resolve(PdfColorSpace.DeviceRgb, [red / (float)byte.MaxValue, green / (float)byte.MaxValue, blue / (float)byte.MaxValue]);
            var gray = ColorState.Resolve(PdfColorSpace.DeviceGray, [red / (float)byte.MaxValue]);
            const string Black = ContentColorants.Black;
            return Gray(ContentColorants.Prove(rgb, ContentColorants.Cyan), byte.MaxValue - max + red)
                && Gray(ContentColorants.Prove(rgb, ContentColorants.Magenta), byte.MaxValue - max + green)
                && Gray(ContentColorants.Prove(rgb, ContentColorants.Yellow), byte.MaxValue - max + blue)
                && Gray(ContentColorants.Prove(rgb, Black), max) && Gray(ContentColorants.Prove(rgb, "Spot"), byte.MaxValue)
                && Gray(ContentColorants.Prove(gray, Black), red) && Gray(ContentColorants.Prove(gray, ContentColorants.Cyan), byte.MaxValue)
                && ContentColorants.AnyVisible([], gray.Space) && !ContentColorants.AnyVisible([Black], gray.Space) && ContentColorants.AnyVisible([Black], rgb.Space);
        });

    /// <summary>Tests each of the three preview channels against its expected paper lightness.</summary>
    /// <param name="proof">The proof color.</param>
    /// <param name="light">The expected common channel value.</param>
    /// <returns>Whether the proof matches.</returns>
    private static bool Gray(in ColorState proof, int light) => proof.Red == light && proof.Green == light && proof.Blue == light;
}
