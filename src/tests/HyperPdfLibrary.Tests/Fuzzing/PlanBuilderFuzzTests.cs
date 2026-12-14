// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Shaping;
using HyperPdfLibrary.TestAssets.Shaping;
using HyperPdfLibrary.Tests.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks script plans, table order and the precedence of caller-selected font features.</summary>
public sealed class PlanBuilderFuzzTests
{
    /// <summary>Each script gets its own stages and a caller-specified alternate. Shared lookups are merged within a stage.</summary>
    [Test]
    public void ScriptPlansRetainAlternateValues() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, rtl) =>
    {
        var fixture = new ShapingFixture();
        fixture.AddAll("ab");
        var a = fixture.Id('a');
        var inner = fixture.Gsub.AddLookup(1, 0, GsubSubtables.SingleDelta([a], 1));
        var alternate = fixture.Gsub.AddLookup(0x03, 0, GsubSubtables.Alternate(new Dictionary<int, int[]> { [a] = fixture.Ids("ab") }));
        fixture.UseGsub("ccmp", inner);
        fixture.UseGsub("locl", inner);
        fixture.UseGsub("salt", alternate);
        fixture.Font.WithTable("kern", ShapingFontBuilder.KernTable(a, fixture.Id('b'), -1));
        var layout = new OtFontLayout(PdfFontSource.Open(fixture.Build()).Source!.Font);
        var value = (int)seed + 1;
        foreach (var kind in Enum.GetValues<ShapingKind>())
        {
            foreach (var vertical in new[] { false, true })
            {
                var script = new ShapingScript(kind.ToString(), kind, [OtTags.Latin]);
                PdfFontFeature[] changes = [new("ccmp", value), PdfFontFeature.Off("kern"), PdfFontFeature.On("kern"), new("salt", value), PdfFontFeature.Off("xxxx")];
                var plan = layout.PlanFor(script, 0, rtl, vertical, changes);
                if (plan.Substitution[0].Count(e => e.Lookup == inner) != 1 || plan.Substitution[0].Single(e => e.Lookup == inner).Value != value
                    || !Array.Exists(plan.Substitution[^1], e => e.Lookup == alternate && e.Value == value) || plan.UsesLegacyKerning == vertical
                    || !ReferenceEquals(plan, layout.PlanFor(script, 0, rtl, vertical, changes)))
                {
                    return false;
                }

                var disabled = layout.PlanFor(script, 0, rtl, vertical, [PdfFontFeature.On("kern"), PdfFontFeature.Off("kern")]);
                if (disabled.UsesLegacyKerning || layout.PlanFor(script, 0, rtl, vertical, null).UsesLegacyKerning == vertical
                    || layout.PlanFor(script, 0, rtl, vertical, [new("salt", value)]).UsesLegacyKerning == vertical)
                {
                    return false;
                }
            }
        }

        return true;
    });
}
