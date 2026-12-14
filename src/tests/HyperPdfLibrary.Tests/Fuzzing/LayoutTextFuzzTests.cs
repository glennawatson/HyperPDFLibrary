// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the whitespace and row boundaries of inferred text.</summary>
public sealed class LayoutTextFuzzTests
{
    /// <summary>Separating words by a row or a horizontal gap inserts one space, unless one is already present.</summary>
    [Test]
    public void SeparatorsPreserveExistingWhitespace() =>
        Gen.Select(Gen.OneOf("one", "one ", string.Empty), Gen.OneOf("two", " two", string.Empty), Gen.Bool, Gen.Bool).Sample(static (first, second, gap, newRow) =>
        {
            const int separated = 8;
            var x = gap ? separated : 1;
            var y = newRow ? separated : 0;
            LayoutItem[] items = [new(new(0, 0, 1, 1), 0, 0, first.Length), new(new(x, y, x + 1, y + 1), 1, first.Length, second.Length)];
            var text = first + second;
            var buffer = new char[text.Length + 1];
            var length = 0;
            LayoutText.AppendRows(text, items, 0, 0, buffer, ref length);
            LayoutText.AppendRows(text, items, 0, items.Length, buffer, ref length);
            var needsSpace = (gap || newRow) && first == "one" && second == "two";
            return buffer.AsSpan(0, length).SequenceEqual(needsSpace ? $"{first} {second}" : text);
        });
}
