// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the channel order and default alpha of colours.</summary>
public sealed class PdfColorFuzzTests
{
    /// <summary>RGB construction sets opaque alpha and the named colours have their documented channels.</summary>
    [Test]
    public void RgbColoursAreOpaque() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Byte).Sample(static (red, green, blue) =>
    {
        var color = new PdfColor(red, green, blue);
        return color.Red == red && color.Green == green && color.Blue == blue && color.Alpha == byte.MaxValue
            && PdfColor.Transparent == new PdfColor(0, 0, 0, 0) && PdfColor.Black == new PdfColor(0, 0, 0)
            && PdfColor.White == new PdfColor(byte.MaxValue, byte.MaxValue, byte.MaxValue);
    });
}
