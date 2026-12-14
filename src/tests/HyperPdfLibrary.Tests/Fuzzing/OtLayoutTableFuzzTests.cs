// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;
using HyperPdfLibrary.TestAssets.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks missing lookup offsets and out-of-range feature indexes in OpenType layout headers.</summary>
public sealed class OtLayoutTableFuzzTests
{
    /// <summary>Unknown features are not selected for a language, and an empty lookup offset does not point into its list header.</summary>
    [Test]
    public void IncompleteListsDoNotResolve() => Gen.Byte.Sample(static seed =>
    {
        const int featureListField = 6;
        const int lookupListField = 8;
        const string latin = "latn";
        const string featureName = "kern";
        var builder = new LayoutTableBuilder();
        var lookup = builder.AddLookup(1, 0);
        var feature = builder.AddFeature(featureName, lookup);
        builder.AddScript(latin, feature);
        var bytes = builder.Build();
        var table = new OtLayoutTable(bytes);
        var lookupList = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(lookupListField));
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(lookupList + sizeof(short)), 0);
        if (table.LookupOffset(lookup) != -1 || !table.TryFindScript(OtTag.Of(latin), out var script))
        {
            return false;
        }

        var lang = table.FindLangSys(script, 0);
        var invalid = (ushort)(1 + seed);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(lang + sizeof(ushort)), invalid);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(lang + featureListField), invalid);
        foreach (var withList in new[] { true, false })
        {
            if (!withList)
            {
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(featureListField), 0);
            }

            var missing = new OtLayoutTable(bytes);
            var matches = new List<int>();
            missing.FindFeatures(lang, OtTag.Of(featureName), matches);
            if (missing.RequiredFeature(lang) != -1 || matches.Count != 0)
            {
                return false;
            }
        }

        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(lookupList), 0);
        return !table.IsPresent && !new OtLayoutTable(default).TryFindScript(OtTag.Of(latin), out _);
    });
}
