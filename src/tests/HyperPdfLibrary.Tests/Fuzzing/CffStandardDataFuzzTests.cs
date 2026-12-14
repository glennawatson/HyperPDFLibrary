// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Data;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the indices shared by the CFF, Expert and Macintosh character sets.</summary>
public sealed class CffStandardDataFuzzTests
{
    /// <summary>Every selected entry names an actual glyph, while out-of-range indices name nothing.</summary>
    [Test]
    public void CharacterSetEntriesResolve() => Gen.Int[0, CffStandardData.StandardStringCount - 1].Sample(static index =>
    {
        var standard = CffStandardData.GetStandardString(index);
        var mac = CffStandardData.GetMacGlyphName(index % CffStandardData.MacGlyphCount);
        var sid = CffStandardTables.ExpertCharset[index % CffStandardTables.ExpertCharset.Length];
        var subset = CffStandardTables.ExpertSubsetCharset[index % CffStandardTables.ExpertSubsetCharset.Length];
        return GlyphNames.IsName(GlyphNames.Find(standard)) && GlyphNames.IsName(GlyphNames.Find(mac))
            && !CffStandardData.GetStandardString(sid).IsEmpty && !CffStandardData.GetStandardString(subset).IsEmpty
            && CffStandardData.GetStandardString(-1).IsEmpty && CffStandardData.GetMacGlyphName(CffStandardData.MacGlyphCount).IsEmpty;
    });
}
