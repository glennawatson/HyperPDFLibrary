// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks font directory offsets, table checksums, padding and the whole-font adjustment independently.</summary>
public sealed class SfntWriterFuzzTests
{
    /// <summary>The tag of the font header table.</summary>
    private const uint Head = 0x68656164;

    /// <summary>The tag of an arbitrary table in the sample font.</summary>
    private const uint Data = 0x64617461;

    /// <summary>The TrueType sfnt version.</summary>
    private const uint Version = 0x00010000;

    /// <summary>Offset of the whole-font checksum adjustment within the header table.</summary>
    private const int Adjustment = 8;

    /// <summary>The required sum of the complete font.</summary>
    private const uint Magic = 0xB1B0AFBA;

    /// <summary>Offset of the first table directory entry.</summary>
    private const int Directory = 12;

    /// <summary>One table directory entry in bytes.</summary>
    private const int Entry = 16;

    /// <summary>The buffer and array writers preserve table bytes, align them to words and emit a matching directory.</summary>
    [Test]
    public void DirectoryDescribesEveryTable() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Bool).Sample(static (bytes, header) =>
        {
            SfntEntry[] tables = header ? [new(Head, new byte[Entry]), new(Data, bytes)] : [new(Data, bytes)];
            var file = SfntWriter.Write(Version, tables, Head, Adjustment, Magic);
            var buffer = default(PooledBuffer);
            try
            {
                SfntWriter.Write(ref buffer, Version, tables, Head, Adjustment, Magic, CancellationToken.None);
                var record = file.AsSpan(Directory, Entry);
                var offset = BinaryPrimitives.ReadInt32BigEndian(record[Adjustment..]);
                var sum = WordSum(bytes);
                return file.AsSpan().SequenceEqual(buffer.WrittenSpan) && BinaryPrimitives.ReadUInt32BigEndian(record) == Data
                    && BinaryPrimitives.ReadUInt32BigEndian(record[sizeof(uint)..]) == sum && SfntChecksum.Compute(bytes) == sum
                    && BinaryPrimitives.ReadInt32BigEndian(record[Directory..]) == bytes.Length && offset == Directory + (tables.Length * Entry)
                    && file.AsSpan(offset, bytes.Length).SequenceEqual(bytes) && (!header || WordSum(file) == Magic);
            }
            finally
            {
                buffer.Dispose();
            }
        });

    /// <summary>Computes the independent sum by placing each byte in its big-endian word position, zero-padding the tail.</summary>
    /// <param name="data">The bytes to sum.</param>
    /// <returns>The checksum modulo 2^32.</returns>
    private static uint WordSum(ReadOnlySpan<byte> data)
    {
        const int BitsInByte = 8;
        uint sum = 0;
        for (var i = 0; i < data.Length; i++)
        {
            sum = unchecked(sum + ((uint)data[i] << ((sizeof(uint) - 1 - (i % sizeof(uint))) * BitsInByte)));
        }

        return sum;
    }
}
