// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks offset, matrix and private dictionary entries against their encoded operands.</summary>
public sealed class CffTopDictFuzzTests
{
    /// <summary>Every supported offset and geometry field retains its own DICT operand.</summary>
    [Test]
    public void EntriesDecodeIndependently() => Gen.Byte.Sample(static n =>
    {
        var dict = new CharstringWriter(false).Numbers(n).Op(0x0F).Numbers(n + 1).Op(0x10).Numbers(n).Op(0x11)
            .Numbers(1, n).Op(0x12).Numbers(n).EscapeOp(0x24).Numbers(n + 1).EscapeOp(0x25).Numbers(0, 0, 0).EscapeOp(0x1E)
            .Numbers(-n, -1, n, 1).Op(0x05).Numbers(n, 0, 0, n, 0, 1).EscapeOp(0x07).ToArray();
        var top = CffTopDict.Read(dict);
        return top.Charset == n && top.Encoding == n + 1 && top.CharStrings == n && top.PrivateSize == 1 && top.PrivateOffset == n
            && top.FdArray == n && top.FdSelect == n + 1 && top.IsCid && top.BoundingBox == new PdfRectangle(-n, -1, n, 1)
            && top.Matrix == new FontMatrix(n, 0, 0, n, 0, 1) && CffTopDict.Read([0x8B, 0x0C, 0x07]).Matrix is null;
    });

    /// <summary>Private and top-level offsets cannot point before a table or past its end.</summary>
    [Test]
    public void OffsetsStayWithinTheirTables() => Gen.Byte.Sample(static seed =>
    {
        var data = new byte[seed + 1];
        var limit = data.Length;
        var negative = new CharstringWriter(false).Numbers(-limit).Op(0x0F).ToArray();
        byte[] subrs = [0x8A, 0x13];
        return CffPrivate.RelativeOffset(data, 1, seed) == limit && Rejects(() => CffTopDict.Read(negative))
            && Rejects(() => CffPrivate.Read(subrs, subrs.Length, 0)) && Rejects(() => CffPrivate.RelativeOffset(data, -1, 0))
            && Rejects(() => CffPrivate.RelativeOffset(data, 0, -1)) && Rejects(() => CffPrivate.RelativeOffset(data, limit + 1, 0))
            && Rejects(() => CffPrivate.RelativeOffset(data, limit, 1)) && Rejects(() => CffIndex.Read(data, -1, out _))
            && Rejects(() => CffIndex.Read(data, limit, out _));
    });

    /// <summary>Checks that malformed DICT data is reported as a PDF format error.</summary>
    /// <param name="read">The reader.</param>
    /// <returns>Whether parsing produced a format error.</returns>
    private static bool Rejects(Action read)
    {
        try
        {
            read();
            return false;
        }
        catch (PdfException ex) when (ex.Error == PdfError.Format)
        {
            return true;
        }
    }
}
