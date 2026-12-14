// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Tests.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks visual run ordering, UTF-16 clusters and preservation of the caller's accumulated glyphs.</summary>
public sealed class PdfOpenTypeShaperFuzzTests
{
    /// <summary>Mixed-direction text reverses only the Hebrew runs; digits remain ordered and earlier output stays untouched.</summary>
    [Test]
    public void VisualOrderPreservesPrefix() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, rtl) =>
    {
        var fixture = new ShapingFixture();
        fixture.AddAll("ab12 ");
        _ = fixture.AddMapped('X', 'א', ShapingFixture.Advance);
        _ = fixture.AddMapped('Y', 'ב', ShapingFixture.Advance);
        var source = PdfFontSource.Open(fixture.Build()).Source!;
        var shaper = new PdfOpenTypeShaper(source);
        var count = 1 + (seed % 0x08);
        var repeated = new string('ב', count);
        var text = rtl ? $"א{repeated} 12 א" : $" ab א{repeated} ab";
        var expected = rtl ? $"X 12 {new string('Y', count)}X" : $" ab {new string('Y', count)}X ab";
        var previous = new PdfShapedGlyph(-1, seed, 1, 1, 1);
        var output = new List<PdfShapedGlyph> { previous };
        if (shaper.Shape([], PdfShapingOptions.Default, output) || output.Count != 1)
        {
            return false;
        }

        if (shaper.Shape(text, PdfShapingOptions.Default, output) != rtl || output[0] != previous)
        {
            return false;
        }

        var glyphs = output.Skip(1).ToArray();
        var letters = new string(glyphs.Select(g => fixture.NameOf(g.Glyph)).ToArray());
        return letters == expected && glyphs.Select(static g => g.Cluster).Order().SequenceEqual(Enumerable.Range(0, text.Length));
    });

    /// <summary>Explicit directions and a script override leave Latin glyph order intact. Supplementary characters consume two UTF-16 units.</summary>
    [Test]
    public void DirectionAndSupplementaryClusters() => Gen.Byte.Sample(static seed =>
    {
        var fixture = new ShapingFixture();
        fixture.AddAll("ab");
        const int scalar = 0x1F600;
        var text = $"a{char.ConvertFromUtf32(scalar + seed)}b";
        var source = PdfFontSource.Open(fixture.Build()).Source!;
        var shaper = new PdfOpenTypeShaper(source);
        var output = new List<PdfShapedGlyph>();
        foreach (var mode in Enum.GetValues<PdfWritingMode>())
        {
            foreach (var direction in new[] { PdfTextDirection.RightToLeft, PdfTextDirection.LeftToRight })
            {
                var options = new PdfShapingOptions(mode) { Direction = direction, Script = "latn" };
                output.Clear();
                var rtl = shaper.Shape(text, options, output);
                if (rtl != (direction == PdfTextDirection.RightToLeft && mode == PdfWritingMode.Horizontal) || output.Count != 0x03
                    || !output.Exists(static g => g.Glyph == 0 && g.Cluster == 1) || !output.Exists(static g => g.Cluster == 0x03))
                {
                    return false;
                }
            }
        }

        return true;
    });
}
