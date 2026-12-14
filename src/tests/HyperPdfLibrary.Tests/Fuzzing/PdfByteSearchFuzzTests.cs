// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.IO;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Compares ranged and windowed byte searches with the matching span operations.</summary>
public sealed class PdfByteSearchFuzzTests
{
    /// <summary>The short-run search reads at most this many bytes at once.</summary>
    private const int ProbeSize = 64;

    /// <summary>The size of the first window.</summary>
    private const int FirstWindow = 4096;

    /// <summary>Searching for a present or missing subsequence agrees across whole-array and windowed sources.</summary>
    [Test]
    public void RangedSearchMatchesSpan() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte, Gen.Bool).Sample(static (bytes, item, fromArray) =>
        {
            byte[] content = [.. bytes, item, item, .. bytes];
            using var memory = new MemoryPdfByteSource(content);
            using var prefix = new PrefixPdfByteSource(memory, content.Length);
            PdfByteSource source = fromArray ? memory : prefix;
            byte[] key = [item, item];
            var start = content.Length / ProbeSize;
            var index = content.AsSpan(start).IndexOf(key);
            var first = index < 0 ? -1 : start + index;
            var end = content.Length - 1;
            return PdfByteSearch.IndexOf(source, key, start) == first && PdfByteSearch.IndexOf(source, key, start: content.Length, end: 0) == -1
                && PdfByteSearch.LastIndexOf(source, key, end) == content.AsSpan(0, end).LastIndexOf(key) && PdfByteSearch.LastIndexOf(source, key, 0) == -1
                && PdfByteSearch.StartsWith(source, bytes.Length, key) && !PdfByteSearch.StartsWith(source, end, key);
        });

    /// <summary>Long needles and matches that cross a window boundary retain their exact offsets.</summary>
    [Test]
    public void LongNeedlesSpanWindows() =>
        Gen.Select(Gen.Byte, Gen.OneOf([1, ProbeSize, FirstWindow, FirstWindow + ProbeSize])).Sample(
            static (value, length) =>
            {
                var needle = new byte[length];
                Array.Fill(needle, value);
                byte[] contents = [.. new byte[FirstWindow - 1], .. needle, .. new byte[FirstWindow]];
                using var memory = new MemoryPdfByteSource(contents);
                using var windowed = new PrefixPdfByteSource(memory, contents.Length);
                byte[] absent = [byte.MaxValue, 0, byte.MaxValue];
                return PdfByteSearch.IndexOf(windowed, needle, 0) == contents.AsSpan().IndexOf(needle)
                    && PdfByteSearch.LastIndexOf(windowed, needle, contents.Length) == contents.AsSpan().LastIndexOf(needle)
                    && PdfByteSearch.IndexOf(windowed, absent, 0) == -1 && PdfByteSearch.LastIndexOf(windowed, absent, contents.Length) == -1;
            },
            iter: ProbeSize);

    /// <summary>Skipping across several probe loads stops on the first non-space or at EOF.</summary>
    [Test]
    public void SkipStopsOnFirstDifferentByte() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (more, terminator) =>
        {
            var count = ProbeSize + more;
            var bytes = new byte[count + (terminator ? 1 : 0)];
            bytes.AsSpan(0, count).Fill((byte)' ');
            using var source = new MemoryPdfByteSource(bytes);
            return PdfByteSearch.SkipAny(source, 0, PdfByteSearch.Space) == count;
        });
}
