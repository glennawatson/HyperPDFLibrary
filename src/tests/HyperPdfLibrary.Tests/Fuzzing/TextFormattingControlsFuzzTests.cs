// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks formatting control removal at BMP and surrogate-pair boundaries.</summary>
public sealed class TextFormattingControlsFuzzTests
{
    /// <summary>Removing controls preserves every other code unit and its recorded origin, including lone surrogates.</summary>
    [Test]
    public void OnlyFormatCharactersAreRemoved() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (position, keepControls) =>
    {
        const string printed = "abcé😀\uD800x\uDC00\uD801";
        const string controls = "\u200D\U000E0061\u202C";
        var offset = position % printed.Length;
        if (char.IsLowSurrogate(printed[offset]) && char.IsHighSurrogate(printed[offset - 1]))
        {
            offset--;
        }

        var inserted = keepControls ? string.Empty : controls;
        var source = printed.Insert(offset, inserted);
        var chars = source.Select(static (ch, i) => new TextBuildChar { Unicode = ch, Group = i }).ToList();
        using var budget = FuzzInputs.Budget();
        TextFormattingControls.Strip(chars, budget.Token);
        return chars.Count == printed.Length && chars.Select(static c => c.Unicode).SequenceEqual(printed)
            && chars.Select(static c => c.Group).SequenceEqual(Enumerable.Range(0, source.Length).Where(i => i < offset || i >= offset + inserted.Length));
    });
}
