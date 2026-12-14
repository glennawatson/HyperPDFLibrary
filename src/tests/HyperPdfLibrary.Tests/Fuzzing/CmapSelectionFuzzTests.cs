// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperPdfLibrary.Fonts.Programs;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a cmap directory chooses the first supported record in each encoding family.</summary>
public sealed class CmapSelectionFuzzTests
{
    /// <summary>Repeated full Unicode records cannot displace a separate BMP map.</summary>
    [Test]
    public void EncodingFamiliesKeepTheirFirstMatch() => Gen.Select(Gen.Bool, Gen.Byte).Sample(static (windowsFirst, seed) =>
    {
        const int header = 4;
        const int record = 8;
        CmapEncodingId full = new(0, 0x04);
        CmapEncodingId windows = new(0x03, 0x0A);
        CmapEncodingId[] encodings =
        [
            windowsFirst ? windows : full, windowsFirst ? full : windows, full, new(0, 1), new(0x03, 1), new(0x03, 0), new(1, 0),
            new(0x03, 0), new(1, 0), new(byte.MaxValue, seed),
        ];
        var tables = header + (encodings.Length * record);
        var data = new byte[tables + (encodings.Length * sizeof(ushort))];
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(sizeof(ushort)), (ushort)encodings.Length);
        for (var i = 0; i < encodings.Length; i++)
        {
            var at = header + (i * record);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(at), (ushort)encodings[i].Platform);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(at + sizeof(ushort)), (ushort)encodings[i].Encoding);
            BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(at + sizeof(uint)), (uint)(tables + (i * sizeof(ushort))));
        }

        var table = new TableRange(0, data.Length);
        var selected = CmapSelection.Read(data, table);
        if (selected != new CmapSelection(tables, tables + (0x03 * sizeof(ushort)), tables + (0x05 * sizeof(ushort)), tables + (0x06 * sizeof(ushort))))
        {
            return false;
        }

        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(tables), ushort.MaxValue);
        if (CmapSelection.Read(data, table).UnicodeFull != tables + sizeof(ushort))
        {
            return false;
        }

        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(header + sizeof(uint)), uint.MaxValue);
        try
        {
            _ = CmapSelection.Read(data, table);
            return false;
        }
        catch (PdfException ex) when (ex.Error == PdfError.Format)
        {
            return true;
        }
    });
}
