// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;
using HyperPdfLibrary.TestAssets.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks vertical glyph substitution in a font with and without class definitions.</summary>
public sealed class VerticalFormsFuzzTests
{
    /// <summary>Only a single substituted glyph can replace a horizontal glyph. Multiple replacements leave the original unchanged.</summary>
    [Test]
    public void SelectsOneVerticalGlyph() => Gen.Byte.Sample(static seed =>
    {
        var glyph = seed + 1;
        var builder = new LayoutTableBuilder();
        var single = builder.AddLookup(1, 0, GsubSubtables.SingleDelta([glyph], 1));
        var multi = builder.AddLookup(sizeof(ushort), 0, GsubSubtables.Multiple(new Dictionary<int, int[]> { [glyph + 1] = [glyph, glyph] }));
        builder.AddScript("hani", builder.AddFeature("vert", single));
        builder.AddScript("latn", builder.AddFeature("vert", multi));
        var subst = builder.Build();
        foreach (var defs in new[] { Array.Empty<byte>(), GdefTable.Build(new Dictionary<int, int> { [glyph] = 1 }, null, null) })
        {
            var forms = new VerticalForms(subst, defs);
            if (!forms.IsPresent || forms.Substitute(glyph, '(') != glyph + 1 || forms.Substitute(glyph, '中') != glyph + 1
                || forms.Substitute(glyph + 1, 'a') != glyph + 1 || forms.Substitute(glyph, 'a') != glyph)
            {
                return false;
            }
        }

        return !new VerticalForms(default, default).IsPresent;
    });
}
