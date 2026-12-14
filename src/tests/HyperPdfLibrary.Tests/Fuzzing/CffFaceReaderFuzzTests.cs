// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which CFF dictionary operators are retained or used as offsets during subsetting.</summary>
public sealed class CffFaceReaderFuzzTests
{
    /// <summary>The top dictionary preserves bounds and matrix operands but ignores unrelated operators.</summary>
    [Test]
    public void TopOperatorsHaveDistinctRoles() => Gen.Byte.Sample(static seed =>
    {
        var dict = new List<byte>();
        CffWriting.Entry(dict, 0x05, -seed, 0, seed, seed);
        CffWriting.Entry(dict, 0x0C07, 1, 0, 0, 1, seed, -seed);
        CffWriting.Entry(dict, 0x0F, seed);
        CffWriting.Entry(dict, 0x11, seed + 1);
        CffWriting.Entry(dict, 0x12, seed, seed + 1);
        CffWriting.Entry(dict, 0x0C1E, 1, seed, 0);
        CffWriting.Entry(dict, 0x0C24, seed);
        CffWriting.Entry(dict, 0x0C25, seed + 1);
        CffWriting.Entry(dict, 0x0C00, 1);
        var bytes = dict.ToArray();
        var offsets = CffFaceReader.ReadOffsets(bytes, CffDictScanner.Scan(bytes));
        return offsets.Charset == seed && offsets.CharStrings == seed + 1 && offsets.PrivateOffset == seed + 1 && offsets.PrivateSize == seed
            && offsets.IsCid && offsets.Registry == 1 && offsets.Ordering == seed && offsets.Supplement == 0 && offsets.FdArray == seed && offsets.FdSelect == seed + 1
            && CffDictScanner.GetInt(bytes, offsets.FontBox, 0) == -seed && CffDictScanner.GetInt(bytes, offsets.FontMatrix, sizeof(uint)) == seed;
    });

    /// <summary>A font dictionary copies drawing operators without copying its name or private pointer. A missing array supplies one empty dictionary.</summary>
    [Test]
    public void FontDictionariesSeparatePrivateData() => Gen.Byte.Sample(static seed =>
    {
        var kept = new List<byte>();
        CffWriting.Entry(kept, 0x0C07, 1, 0, 0, 1, seed, 0);
        var dict = new List<byte>(kept);
        CffWriting.Entry(dict, 0x0C26, seed);
        CffWriting.Entry(dict, 0x12, 0, 0);
        byte[] bytes = [0, .. CffWriting.SingleIndex(dict.ToArray())];
        var missing = CffFaceReader.ReadFontDicts([], 0);
        byte[] empty = [1, 0, 0x04, 1, 0, 0, 0, 0, 0, 0, 0, 0];
        return CffFaceReader.ReadFontDicts(bytes, 1) is [var only] && only.Kept.SequenceEqual(kept) && only.PrivateKept.Length == 0
            && missing is [var fallback] && fallback.Kept.Length == 0 && !CffFaceReader.TryRead(empty, out _);
    });
}
