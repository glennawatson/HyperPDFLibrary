// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks pooled glyph runs preserve clusters through insertion, movement and reuse.</summary>
public sealed class GlyphBufferFuzzTests
{
    /// <summary>Moving glyphs both ways and replacing a run retain the records outside the edit.</summary>
    [Test]
    public void RecordsAndPositionsSurviveReuse() => Gen.Byte.Array[1, byte.MaxValue].Sample(static bytes =>
    {
        var codes = Array.ConvertAll(bytes, static b => (int)b);
        using var buffer = Run(codes);
        var first = buffer.Items[0];
        buffer.Move(0, 0);
        buffer.Move(0, buffer.Count - 1);
        buffer.Move(buffer.Count - 1, 0);
        if (!Matches(buffer, codes) || buffer.Items[0] != first)
        {
            return false;
        }

        buffer.Replace(0, 1, [first, first]);
        buffer.Remove(0, 1);
        buffer.BeginPositions();
        var intact = Matches(buffer, codes) && buffer.Positions.Length == buffer.Count && buffer.Items[0] == first;
        buffer.Clear(buffer.Capacity + 1);
        buffer.Add(first);
        buffer.BeginPositions();
        buffer.Positions[0] = new(1, 1, 1) { AttachTo = 0, AttachX = 1, AttachY = -1 };
        buffer.BeginPositions();
        return intact && buffer.Count == 1 && buffer.Items[0] == first
            && buffer.Positions[0] is { XAdvance: 0, XOffset: 0, YOffset: 0, AttachTo: -1, AttachX: 0, AttachY: 0, Attach: AttachKind.None };
    });

    /// <summary>Builds a run with its original source index retained as the cluster.</summary>
    /// <param name="codes">The Unicode sequence.</param>
    /// <returns>The disposable buffer.</returns>
    internal static GlyphBuffer Run(params int[] codes)
    {
        var result = new GlyphBuffer(1);
        for (var i = 0; i < codes.Length; i++)
        {
            result.Add(new(codes[i], i, codes[i]));
        }

        return result;
    }

    /// <summary>Checks the sequence of output characters without conflating them with their cluster indices.</summary>
    /// <param name="run">The shaped run.</param>
    /// <param name="codes">The expected character order.</param>
    /// <returns>Whether the characters agree.</returns>
    internal static bool Matches(GlyphBuffer run, params int[] codes) =>
        run.Items.ToArray().Select(static glyph => glyph.CodePoint).SequenceEqual(codes);
}
