// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks face and table directory boundaries of standalone and collection fonts.</summary>
public sealed class SfntFontFuzzTests
{
    /// <summary>Only a face listed in the collection can be read, and every listed table must fit in the file.</summary>
    [Test]
    public void DirectoriesBoundFacesAndTables() => Gen.Byte.Sample(static seed =>
    {
        const int directory = 16;
        const int header = 12;
        const int record = 16;
        var data = new byte[directory + header + record + seed];
        BinaryPrimitives.WriteUInt32BigEndian(data, SfntTags.Collection);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(0x08), 1);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(header), directory);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(directory), SfntTags.VersionOne);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(directory + sizeof(uint)), 1);
        var table = data.AsSpan(directory + header);
        BinaryPrimitives.WriteUInt32BigEndian(table, SfntTags.Cvt);
        BinaryPrimitives.WriteInt32BigEndian(table[0x08..], data.Length - seed);
        BinaryPrimitives.WriteInt32BigEndian(table[header..], seed);
        if (!SfntFont.TryRead(data, 0, out var face, out _) || !face.IsCollection || face.TableMemory(SfntTags.Cvt).Length != seed || face.Table(SfntTags.Cvt).Length != seed
            || SfntFont.TryRead(data, 1, out _, out _) || SfntFont.TryRead([], seed + 1, out _, out _))
        {
            return false;
        }

        BinaryPrimitives.WriteInt32BigEndian(table[header..], seed + 1);
        if (!FuzzInputs.RejectsFormat(() => SfntFont.TryRead(data, 0, out _, out _)))
        {
            return false;
        }

        BinaryPrimitives.WriteInt32BigEndian(table[0x08..], data.Length + 1);
        if (!FuzzInputs.RejectsFormat(() => SfntFont.TryRead(data, 0, out _, out _)))
        {
            return false;
        }

        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(header), data.Length);
        if (!FuzzInputs.RejectsFormat(() => SfntFont.TryRead(data, 0, out _, out _)))
        {
            return false;
        }

        foreach (var count in new[] { data.Length, ushort.MaxValue + seed })
        {
            BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(0x08), count);
            if (!FuzzInputs.RejectsFormat(() => SfntFont.TryRead(data, 0, out _, out _)))
            {
                return false;
            }
        }

        return true;
    });
}
