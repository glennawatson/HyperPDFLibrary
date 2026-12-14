// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the relationship between face style information and the PDF descriptor bits.</summary>
public sealed class EmbeddedFontPlannerFuzzTests
{
    /// <summary>Style bits are independent; exactly one of symbolic and nonsymbolic is always set.</summary>
    [Test]
    public void DescriptorBitsReflectFaceStyles()
    {
        var facts = PdfFontSource.OpenOrThrow(TestFont.Create()).Facts;
        Gen.Byte.Sample(
            seed =>
            {
                var style = (FaceStyleFlags)seed;
                var flags = (FontFlags)EmbeddedFontPlanner.Flags(facts with { Style = style });
                return ((flags & FontFlags.FixedPitch) != 0) == ((style & FaceStyleFlags.FixedPitch) != 0)
                    && ((flags & FontFlags.Serif) != 0) == ((style & FaceStyleFlags.Serif) != 0)
                    && ((flags & FontFlags.Italic) != 0) == ((style & FaceStyleFlags.Italic) != 0)
                    && ((flags & FontFlags.Nonsymbolic) != 0) == ((style & FaceStyleFlags.UnicodeCmap) != 0)
                    && ((flags & FontFlags.Symbolic) != 0) != ((flags & FontFlags.Nonsymbolic) != 0);
            },
            iter: FuzzInputs.CombinedCases);
    }
}
