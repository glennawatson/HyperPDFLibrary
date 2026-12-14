// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks fixed glyph codes, Unicode mappings and immutable subset snapshots.</summary>
public sealed class EmbeddedGlyphUseFuzzTests
{
    /// <summary>Invalid fixed codes never enter the subset. Freezing orders valid codes and prevents new mappings from changing the published text table.</summary>
    [Test]
    public void FixedCodesRetainOnlyValidMappings() => Gen.Byte.Sample(static seed =>
    {
        var high = seed + sizeof(ushort);
        var use = new EmbeddedGlyphUse(0x08, [0, high, 1, -1, EmbeddedGlyphUse.MaxCode + 1]);
        var name = new string((char)(0x0100 + seed), 1);
        if (use.GetCode(1) != high || use.GetCode(sizeof(ushort)) != 1 || use.GetCode(0x03) != 0 || use.GetCode(sizeof(uint)) != 0
            || use.GetCode(0x05) != 0 || use.GetCode(-1) != 0 || use.GetCode(int.MaxValue) != 0 || use.Count != sizeof(ushort))
        {
            return false;
        }

        if (!use.RecordText(high, name) || !use.RecordText(high, name) || use.RecordText(high, "other") || !use.RecordText(0, "missing") || !use.RecordText(1, []))
        {
            return false;
        }

        var snapshot = use.Freeze();
        _ = use.RecordText(1, "new");
        return snapshot.Codes.SequenceEqual(new[] { 1, high }) && snapshot.Glyphs.SequenceEqual(new[] { sizeof(ushort), 1 })
            && snapshot.Texts.Count == 1 && snapshot.Texts[high] == name && use.GetCode(1) == high;
    });
}
