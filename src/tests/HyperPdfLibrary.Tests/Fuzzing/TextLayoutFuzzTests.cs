// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks wrapped lines against their source text, including space and paragraph boundaries.</summary>
public sealed class TextLayoutFuzzTests
{
    /// <summary>The glyph size makes the width in points equal to the number of glyphs.</summary>
    private const int GlyphUnits = 1000;

    /// <summary>Wrapping retains every non-space glyph exactly once, and measures only through the last non-space of each line.</summary>
    [Test]
    public void EveryLineMeasuresTheGlyphsItShows() =>
        Gen.Select(Gen.Byte, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (length, feed, space, narrow) =>
        {
            using var budget = FuzzInputs.Budget();
            using var text = FormCodes.Rent(null);
            var separator = space ? " " : string.Empty;
            var source = $"a{separator}{new string('b', length)}{(feed ? "\n" : separator)} c  ";
            var maxWidth = narrow ? 0 : "a b".Length;
            text.Begin(source.Length, 1);
            for (var i = 0; i < source.Length; i++)
            {
                var c = source[i];
                text.Set(i, new(c, 1), 1, c switch { ' ' => FormCodes.Space, '\n' => FormCodes.LineFeed, _ => FormCodes.Ordinary });
            }

            var first = TextLayout.FirstLine(text, GlyphUnits);
            var paragraph = source.Split('\n')[0];
            if (first.Start != 0 || first.Length != paragraph.Length || Math.Abs(first.Width - paragraph.TrimEnd().Length) > 0)
            {
                return false;
            }

            var lines = default(TextLines);
            try
            {
                TextLayout.Wrap(text, GlyphUnits, maxWidth, ref lines, budget.Token);
                var recovered = new StringBuilder();
                for (var i = 0; i < lines.Count; i++)
                {
                    var line = lines[i];
                    var actual = source.Substring(line.Start, line.Length);
                    if (actual.Contains('\n') || Math.Abs(line.Width - actual.TrimEnd().Length) > 0 || line.Width > Math.Max(1, maxWidth))
                    {
                        return false;
                    }

                    _ = recovered.Append(actual);
                }

                lines.Clear();
                return lines.Count == 0 && recovered.Replace(" ", string.Empty).ToString()
                    == source.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal);
            }
            finally
            {
                lines.Dispose();
            }
        });
}
