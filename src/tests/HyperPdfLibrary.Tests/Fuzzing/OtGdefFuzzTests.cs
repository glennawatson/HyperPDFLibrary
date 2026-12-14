// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;
using HyperPdfLibrary.TestAssets.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks mark sets and attachment classes against their encoded definitions.</summary>
public sealed class OtGdefFuzzTests
{
    /// <summary>Absent definitions, absent sets and out-of-range set numbers never classify a glyph.</summary>
    [Test]
    public void MarkSetsFollowCoverage() => Gen.Byte.Sample(static glyph =>
    {
        var classes = new Dictionary<int, int> { [glyph] = GdefTable.Mark };
        var attachments = new Dictionary<int, int> { [glyph] = glyph + 1 };
        var bytes = GdefTable.Build(classes, attachments, [[glyph], [glyph + 1]]);
        var gdef = new OtGdef(bytes);
        var old = new OtGdef(GdefTable.Build(classes, null, null));
        var shortHeader = new OtGdef(bytes.AsMemory(0, 0x0C));
        return gdef.HasGlyphClasses && gdef.GlyphClass(glyph) == GdefTable.Mark && gdef.MarkAttachClass(glyph) == glyph + 1
            && gdef.MarkAttachClass(glyph + 1) == 0 && gdef.IsInMarkSet(0, glyph) && !gdef.IsInMarkSet(1, glyph) && gdef.IsInMarkSet(1, glyph + 1)
            && !gdef.IsInMarkSet(-1, glyph) && !gdef.IsInMarkSet(sizeof(ushort), glyph) && !shortHeader.IsInMarkSet(0, glyph) && !old.IsInMarkSet(0, glyph);
    });
}
