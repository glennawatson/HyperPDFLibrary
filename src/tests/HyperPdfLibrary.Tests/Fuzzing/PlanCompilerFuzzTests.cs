// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;
using HyperPdfLibrary.TestAssets.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks language selection and merging a required OpenType feature with a requested lookup.</summary>
public sealed class PlanCompilerFuzzTests
{
    /// <summary>The required feature is always applied in stage zero and keeps the higher value requested by the language.</summary>
    [Test]
    public void SelectedLanguageMergesRequiredFeature() => Gen.Byte.Sample(static seed =>
    {
        const string latin = "latn";
        const string chosen = "TRK";
        const string featureName = "liga";
        var builder = new LayoutTableBuilder();
        var first = builder.AddLookup(1, 0, []);
        var second = builder.AddLookup(1, 0, []);
        var feature = builder.AddFeature(featureName, second, first);
        builder.AddScript(latin);
        builder.AddLanguage(latin, "ENG");
        builder.AddLanguage(latin, chosen, feature);
        var bytes = builder.Build();
        var table = new OtLayoutTable(bytes);
        var latinTag = OtTag.Of(latin);
        if (!table.TryFindScript(latinTag, out var script) || table.LookupOffset(-1) != -1 || table.LookupOffset(second) <= table.LookupOffset(first))
        {
            return false;
        }

        var language = OtTag.Of(chosen);
        var selected = table.FindLangSys(script, language);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(selected + sizeof(short)), (ushort)feature);
        var requested = new FeatureRequest(OtTag.Of(featureName), 0x08, seed + 1);
        FeatureRequest[][] stages = [[requested], []];
        var plan = PlanCompiler.Compile(table, [0, latinTag], language, stages);
        if (plan[0] is not [var a, var b] || a != new LookupEntry(first, requested.Mask | ShapeMasks.Global, seed + 1) || b != (a with { Lookup = second }) || plan[1].Length != 0)
        {
            return false;
        }

        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(script), 0);
        var other = new LayoutTableBuilder();
        other.AddScript("arab", other.AddFeature(featureName, other.AddLookup(1, 0, [])));
        return table.FindLangSys(script, OtTag.Of("FRA")) == -1 && PlanCompiler.Compile(table, [latinTag], 0, stages)[0].Length == 0
            && PlanCompiler.Compile(new(other.Build()), [latinTag], language, stages)[0].Length == 0
            && new OtLayoutTable(default).LookupOffset(0) == -1;
    });
}
