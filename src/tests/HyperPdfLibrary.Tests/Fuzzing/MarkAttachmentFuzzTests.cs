// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Shaping;
using HyperPdfLibrary.TestAssets.Shaping;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the class, component and anchor chosen for each kind of mark attachment.</summary>
public sealed class MarkAttachmentFuzzTests
{
    /// <summary>The first glyph in the generated coverage tables.</summary>
    private const int BaseGlyph = 10;

    /// <summary>The mark glyph.</summary>
    private const int MarkGlyph = BaseGlyph + 1;

    /// <summary>Marks stack only within a ligature component, and base attachment skips intervening marks.</summary>
    [Test]
    public void BaseAndMarkAnchors() => Gen.Select(Gen.Byte, Gen.SByte).Sample(static (x, y) =>
    {
        var marks = new Dictionary<int, MarkAnchor> { [MarkGlyph] = new(0, new(-x, -y)) };
        var bases = new Dictionary<int, Anchor?[]> { [BaseGlyph] = [new Anchor(x, y)] };
        var table = GposSubtables.MarkToBase(marks, bases, 1);
        using var buffer = new GlyphBuffer(sizeof(uint));
        var engine = new LayoutEngine(new(table), new(default), buffer, true, false);
        var below = new GlyphRecord(BaseGlyph, 0, 0) { GlyphClass = GdefTable.Base };
        var mark = new GlyphRecord(MarkGlyph, 1, 1) { GlyphClass = GdefTable.Mark, LigatureId = x + 1, LigatureComponent = 1 };
        buffer.Add(below);
        buffer.Add(mark);
        buffer.Add(mark);
        buffer.BeginPositions();
        if (MarkAttachment.Apply(engine, sizeof(uint), 0, 0) || !GposLookups.Apply(engine, sizeof(uint), 0, sizeof(ushort), out _)
            || buffer.Positions[^1].AttachTo != 0 || buffer.Positions[^1].AttachX != x + x || buffer.Positions[^1].AttachY != y + y)
        {
            return false;
        }

        const int stack = 6;
        buffer.Items[0] = mark;
        if (MarkAttachment.Apply(engine, stack, 0, 0) || MarkAttachment.Apply(engine, sizeof(uint), 0, 1))
        {
            return false;
        }

        buffer.Items[0] = below;
        if (MarkAttachment.Apply(engine, stack, 0, 1))
        {
            return false;
        }

        buffer.Items[0] = mark with { Glyph = BaseGlyph };
        if (!GposLookups.Apply(engine, stack, 0, 1, out _))
        {
            return false;
        }

        buffer.Items[0].LigatureId = -1;
        if (MarkAttachment.Apply(engine, stack, 0, 1))
        {
            return false;
        }

        buffer.Items[0] = mark with { Glyph = BaseGlyph, LigatureComponent = 0 };
        return !MarkAttachment.Apply(engine, stack, 0, 1);
    });

    /// <summary>A mark selects its own component or the last one, and absent ligature records never attach it.</summary>
    [Test]
    public void LigatureComponentsAndMissingRecords() => Gen.Select(Gen.Byte, Gen.SByte).Sample(static (x, y) =>
    {
        const int type = 5;
        var marks = new Dictionary<int, MarkAnchor> { [MarkGlyph] = new(0, new(0, 0)) };
        var ligatures = new Dictionary<int, Anchor?[][]> { [BaseGlyph] = [[new Anchor(x, y)], [new Anchor(-x, -y)]] };
        var table = GposSubtables.MarkToLigature(marks, ligatures, 1);
        using var buffer = new GlyphBuffer(sizeof(ushort));
        buffer.Add(new(BaseGlyph, 0, 0) { GlyphClass = GdefTable.Ligature, LigatureId = 1 });
        buffer.Add(new(MarkGlyph, 1, 1) { GlyphClass = GdefTable.Mark });
        buffer.BeginPositions();
        var engine = new LayoutEngine(new(table), new(default), buffer, true, false);
        foreach (var id in new[] { 0, 1 })
        {
            foreach (var component in new[] { 0, 1, sizeof(ushort), byte.MaxValue })
            {
                buffer.Items[1].LigatureId = id;
                buffer.Items[1].LigatureComponent = component;
                var useFirst = id == 1 && component == 1;
                if (!GposLookups.Apply(engine, type, 0, 1, out _) || buffer.Positions[1].AttachX != (useFirst ? x : -x) || buffer.Positions[1].AttachY != (useFirst ? y : -y))
                {
                    return false;
                }
            }
        }

        var markArray = BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(0x08));
        var ligArray = BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(0x0A));
        var attach = ligArray + BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(ligArray + sizeof(ushort)));
        foreach (var field in new[] { 0x06, markArray, markArray + sizeof(uint), ligArray, ligArray + sizeof(ushort), attach, attach + sizeof(uint) })
        {
            var damaged = (byte[])table.Clone();
            damaged.AsSpan(field, sizeof(ushort)).Clear();
            engine.Begin(new(damaged), new(default), true, false);
            if (MarkAttachment.Apply(engine, type, 0, 1))
            {
                return false;
            }
        }

        var bases = new Dictionary<int, Anchor?[]> { [BaseGlyph] = [null] };
        table = GposSubtables.MarkToBase(marks, bases, 1);
        engine.Begin(new(table), new(default), true, false);
        if (MarkAttachment.Apply(engine, sizeof(uint), 0, 1))
        {
            return false;
        }

        var baseArray = BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(0x0A));
        table.AsSpan(baseArray, sizeof(ushort)).Clear();
        return !MarkAttachment.Apply(engine, sizeof(uint), 0, 1);
    });
}
