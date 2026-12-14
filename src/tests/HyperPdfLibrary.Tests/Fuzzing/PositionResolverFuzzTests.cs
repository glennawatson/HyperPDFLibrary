// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks mark and cursive placement in font design units.</summary>
public sealed class PositionResolverFuzzTests
{
    /// <summary>The pen moves in visual order; both directions place the mark on its base, including the intervening cursive glyph.</summary>
    [Test]
    public void MarkOffsetsAccountForInterveningAdvances() => Gen.Select(Gen.Byte, Gen.SByte, Gen.SByte).Sample(static (advance, x, y) =>
    {
        using var buffer = new GlyphBuffer(0x03);
        buffer.Add(new(1, 0, 'A'));
        buffer.Add(new(1, 1, 'B'));
        buffer.Add(new(1, sizeof(ushort), 0x0300) { GlyphClass = 0x03 });
        foreach (var rtl in new[] { false, true })
        {
            buffer.BeginPositions();
            var positions = buffer.Positions;
            positions[0] = new(advance, x, y);
            positions[1] = new(advance + 1, 0, 1) { Attach = AttachKind.Cursive, AttachTo = 0, AttachY = y };
            positions[^1] = new(advance, 0, 0) { Attach = AttachKind.Mark, AttachTo = 0, AttachX = x, AttachY = y };
            PositionResolver.ZeroMarkAdvances(buffer);
            PositionResolver.Resolve(buffer, rtl);
            var distance = rtl ? advance + 1 : -(advance + advance + 1);
            if (positions[0].XAdvance != advance || positions[1].YOffset != 1 + y + y || positions[^1].XAdvance != 0
                || positions[^1].XOffset != x + x + distance || positions[^1].YOffset != y + y)
            {
                return false;
            }
        }

        return true;
    });
}
