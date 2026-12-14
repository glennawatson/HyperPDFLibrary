// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Programs;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks all sfnt signatures and ranges in the first face of a TrueType collection.</summary>
public sealed class SfntDirectoryFuzzTests
{
    /// <summary>The first face follows the collection's offset array.</summary>
    private const int Face = 16;

    /// <summary>The sfnt directory header size.</summary>
    private const int Header = 12;

    /// <summary>A record holds four double words.</summary>
    private const int Record = 16;

    /// <summary>Tables use absolute offsets even inside collections; truncated records and out-of-range faces cannot be read.</summary>
    [Test]
    public void CollectionOffsetsFindFirstFace() => Gen.Byte.Array[1, byte.MaxValue].Sample(static payload =>
    {
        const int record = Face + Header;
        const int body = record + Record;
        var data = new byte[body + payload.Length];
        "ttcf"u8.CopyTo(data);
        data[Face - 1] = Face;
        data[Face + sizeof(uint) + 1] = 1;
        "head"u8.CopyTo(data.AsSpan(record));
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(record + sizeof(ulong)), body);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(record + Header), (uint)payload.Length);
        payload.CopyTo(data, body);
        foreach (var tag in new uint[] { 0x00010000, 0x74727565, 0x4F54544F })
        {
            BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(Face), tag);
            if (!SfntDirectory.TryRead(data, out var dir) || dir.Offset != Face || dir.TableCount != 1
                || !dir.Find(data, SfntDirectory.Head).Of(data).SequenceEqual(payload) || !dir.Find(data, SfntDirectory.Maxp).IsEmpty
                || SfntDirectory.TryRead(data.AsSpan(0, body - 1), out _))
            {
                return false;
            }
        }

        var parsed = new SfntDirectory(Face, 1);
        var lengthPastEnd = FuzzInputs.RejectsFormat(() => parsed.Find(data.AsSpan(0, data.Length - 1), SfntDirectory.Head));
        var startPastEnd = FuzzInputs.RejectsFormat(() => parsed.Find(data.AsSpan(0, body - 1), SfntDirectory.Head));
        return lengthPastEnd && startPastEnd && FuzzInputs.RejectsFormat(() => SfntDirectory.TryRead(data.AsSpan(0, record - 1), out _))
            && !SfntDirectory.TryRead("fake"u8, out _);
    });
}
