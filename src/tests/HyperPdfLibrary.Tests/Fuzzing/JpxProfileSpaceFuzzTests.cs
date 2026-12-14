// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Colors;
using HyperPdfLibrary.Graphics.Images;
using HyperPdfLibrary.Tests.Graphics;
using static HyperPdfLibrary.Tests.Graphics.IccTestProfileBuilder;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the ICC colour spaces accepted by JPEG 2000 decoding.</summary>
public sealed class JpxProfileSpaceFuzzTests
{
    /// <summary>Gray, RGB and CMYK profiles keep their channel counts. Only sRGB maps directly to device RGB.</summary>
    [Test]
    public void ProfilesSelectSuitableColourSpaces() => Gen.Byte.Sample(CheckProfile, iter: sizeof(uint));

    /// <summary>Checks the supported and unsupported channel signatures with a generated gray curve.</summary>
    /// <param name="gamma">The gray curve adjustment.</param>
    /// <returns>Whether each profile produced the expected space.</returns>
    private static bool CheckProfile(byte gamma)
    {
        var gray = Profile(Version2, "GRAY", "XYZ ", new Tag("kTRC", GammaCurve(1 + (gamma / (double)byte.MaxValue))));
        var wide = Profile(Version2, "5CLR", "Lab ", new Tag("A2B0", Lut8(0x05, sizeof(ushort), static p => [p[0], p[1], p[^1]])));
        return JpxProfileSpace.Create([]) is null && JpxProfileSpace.Create([gamma]) is null && JpxProfileSpace.Create(wide) is null
            && JpxProfileSpace.Create(gray) is IccBasedColorSpace { Components: 1 }
            && JpxProfileSpace.Create(BlackPointCompensationTests.CmykProfile()) is IccBasedColorSpace { Components: sizeof(uint) }
            && JpxProfileSpace.Create(IccTransformTests.Display([0x0100])) is IccBasedColorSpace { Components: 0x03 }
            && ReferenceEquals(JpxProfileSpace.Create(IccTransformTests.Display(IccTransformTests.SrgbCurve())), PdfColorSpace.DeviceRgb);
    }
}
