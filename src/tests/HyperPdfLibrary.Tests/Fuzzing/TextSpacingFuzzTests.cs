// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Drawing;
using HyperPdfLibrary.Fonts;
using HyperPdfLibrary.Text;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks gap thresholds for fonts with a standard, remapped or missing space.</summary>
public sealed class TextSpacingFuzzTests
{
    /// <summary>A remapped space sets the same threshold as a space at code 32, and no space uses the default threshold.</summary>
    [Test]
    public void SpaceWidthDeterminesThreshold() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (space, sample) =>
    {
        var state = new TextPageBuildState();
        var width = (float)sample / byte.MaxValue;
        const float Min = 0.2F;
        const float Max = 0.5F;
        const float Share = 0.5F;
        const float Missing = 0.125F;
        foreach (var code in new[] { -1, (int)' ', space })
        {
            var font = new MappedFont(code, width);
            var threshold = code < 0 ? Missing : Share * Math.Clamp(width, Min, Max);
            if (!TextGeometry.Same(threshold, TextSpacing.ThresholdEm(state, font)) || !TextGeometry.Same(threshold, TextSpacing.ThresholdEm(state, font)))
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>A single-byte font with explicit width and encoding.</summary>
    /// <param name="space">The code mapped to a space, or -1 for none.</param>
    /// <param name="width">The advance of its glyphs.</param>
    private sealed class MappedFont(int space, float width) : PdfFont(new(null))
    {
        /// <inheritdoc/>
        public override int ReadCode(ReadOnlySpan<byte> bytes, out int code)
        {
            code = bytes.IsEmpty ? 0 : bytes[0];
            return bytes.IsEmpty ? 0 : 1;
        }

        /// <inheritdoc/>
        public override float GetWidth(int code) => width;

        /// <inheritdoc/>
        public override PdfPath? GetOutline(int code) => null;

        /// <inheritdoc/>
        public override int GetUnicode(int code, Span<char> destination)
        {
            if (code != space && code != 'x')
            {
                return 0;
            }

            destination[0] = code == space ? ' ' : 'x';
            return 1;
        }
    }
}
