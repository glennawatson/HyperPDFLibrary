// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how line joining treats split words and scripts that do not use spaces.</summary>
public sealed class TextLineOrderFuzzTests
{
    /// <summary>Only two CJK characters can cross a line without a generated break or a hyphen.</summary>
    [Test]
    public void CjkNeighborsJoinWithoutABreak() => Gen.Select(Gen.OneOf('a', '字'), Gen.OneOf('b', '語')).Sample(static (previous, next) =>
    {
        var state = new TextPageBuildState();
        state.Chars.Add(default(TextBuildChar) with { InText = true, Unicode = previous });
        state.LineChars.Add(default(TextBuildChar) with { InText = true, Unicode = next });
        TextLineOrder.Complete(state);
        var separator = previous == '字' && next == '語' ? string.Empty : "\r\n";
        return string.Concat(state.Chars.Select(static c => c.Unicode)) == $"{previous}{separator}{next}";
    });

    /// <summary>A soft hyphen always joins; a hard hyphen needs a preceding letter that belongs to the text.</summary>
    [Test]
    public void HyphensRespectPrintedNeighbors() => Gen.Select(Gen.OneOf('a', '!'), Gen.OneOf('-', '\u2010', '\u00AD'), Gen.Bool).Sample(static (left, hyphen, printed) =>
    {
        var state = new TextPageBuildState();
        state.Chars.Add(default(TextBuildChar) with { InText = printed, Unicode = left });
        state.Chars.Add(default(TextBuildChar) with { InText = true, Unicode = hyphen });
        state.LineChars.Add(default(TextBuildChar) with { InText = true, Unicode = 'z' });
        TextLineOrder.Complete(state);
        var joined = hyphen == '\u00AD' || (printed && left == 'a');
        return state.Chars[1].InText != joined && (state.Chars[1].Kind == PdfTextCharKind.Hyphen) == joined;
    });
}
