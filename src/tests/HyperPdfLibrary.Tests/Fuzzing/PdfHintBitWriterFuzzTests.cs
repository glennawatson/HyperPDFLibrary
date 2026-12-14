// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks bit-field order and row padding in linearization hints.</summary>
public sealed class PdfHintBitWriterFuzzTests
{
    /// <summary>The width of an output byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Writing arbitrary partial fields preserves every bit, most significant first.</summary>
    [Test]
    public void AlignedRowsHaveZeroPadding() =>
        Gen.Select(Gen.UInt, Gen.Int[0, sizeof(uint) * ByteBits], Gen.Byte).Sample(static (number, width, tail) =>
        {
            var writer = default(PdfHintBitWriter);
            try
            {
                writer.Write(number, width);
                writer.Align();
                writer.Write(tail, ByteBits);
                writer.Align();
                var row = writer.WrittenSpan;
                var rowBytes = (width + ByteBits - 1) / ByteBits;
                if (writer.ByteCount != rowBytes + 1 || row[^1] != tail)
                {
                    return false;
                }

                for (var i = 0; i < rowBytes * ByteBits; i++)
                {
                    var observed = (row[i / ByteBits] >> (ByteBits - 1 - (i % ByteBits))) & 1;
                    var expected = i < width ? (number >> (width - 1 - i)) & 1U : 0;
                    if (observed != expected)
                    {
                        return false;
                    }
                }

                return true;
            }
            finally
            {
                writer.Dispose();
            }
        });
}
