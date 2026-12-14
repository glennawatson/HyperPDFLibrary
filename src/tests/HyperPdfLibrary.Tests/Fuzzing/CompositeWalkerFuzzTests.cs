// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how TrueType composite glyph records advance past transforms and arguments.</summary>
public sealed class CompositeWalkerFuzzTests
{
    /// <summary>All transform forms lead to the next glyph index, including when the arguments use words.</summary>
    [Test]
    public void ComponentIndicesFollowTheirTransforms() => Gen.UShort.Sample(static glyph =>
    {
        const int header = 10;
        const int componentHeader = 4;
        foreach (var flags in new byte[] { 0, 0x08, 0x40, 0x80 })
        {
            foreach (var argsFlag in new byte[] { 0, 1 })
            {
                var transformBytes = flags switch { 0x08 => sizeof(short), 0x40 => sizeof(int), 0x80 => sizeof(long), _ => 0 };
                var second = header + componentHeader + (argsFlag == 1 ? sizeof(int) : sizeof(short)) + transformBytes;
                var data = new byte[second + componentHeader + sizeof(short)];
                BinaryPrimitives.WriteInt16BigEndian(data, -1);
                data[header + 1] = (byte)(flags | argsFlag | 0x20);
                BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(header + sizeof(short)), glyph);
                BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(second + sizeof(short)), (ushort)~glyph);
                var walker = new CompositeWalker(data);
                if (!walker.MoveNext() || walker.Glyph != glyph || walker.GlyphOffset != header + sizeof(short)
                    || !walker.MoveNext() || walker.Glyph != (ushort)~glyph || walker.GlyphOffset != second + sizeof(short) || walker.MoveNext())
                {
                    return false;
                }
            }
        }

        return true;
    });
}
