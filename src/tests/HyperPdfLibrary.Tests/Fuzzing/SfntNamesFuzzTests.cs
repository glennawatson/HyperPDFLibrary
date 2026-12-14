// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which characters survive when a font name is written into a PDF.</summary>
public sealed class SfntNamesFuzzTests
{
    /// <summary>Control characters, delimiters and non-ASCII text cannot enter a PostScript name. The fallback obeys the same rules.</summary>
    [Test]
    public void PostScriptNamesAreBoundedPrintableTokens() => Gen.Byte.Sample(static seed =>
    {
        const int limit = 63;
        const string rejected = "()<>[]{}/% \t\u00ff";
        var clean = new string((char)('A' + (seed % 0x1A)), limit + seed);
        var expected = clean[..limit];
        return SfntNames.ToPostScriptName($"{rejected}{clean}", "Unused") == expected && SfntNames.ToPostScriptName(null, $"{clean}{rejected}") == expected
            && SfntNames.ToPostScriptName(rejected, string.Empty) == "EmbeddedFont";
    });
}
