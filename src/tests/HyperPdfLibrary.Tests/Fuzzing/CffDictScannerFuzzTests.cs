// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Programs;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that copying CFF dictionary entries neither loses operand bytes nor invents operators at the end.</summary>
public sealed class CffDictScannerFuzzTests
{
    /// <summary>Short and long integers, fixed-point digits and real numbers remain within the boundaries of their operator.</summary>
    [Test]
    public void OnlyCompleteEntriesAreCopied() => Gen.Select(Gen.Byte, Gen.Int, Gen.Bool).Sample(static (seed, value, upperTerminator) =>
    {
        const int escape = 0x0C;
        var op = (escape << 0x08) | seed;
        var source = new List<byte>();
        CffWriting.Entry(source, op, value);
        byte[] lengths = [0x1C, 0, seed, 0xF7, seed, 0x1E, 0x12, upperTerminator ? (byte)0xF0 : (byte)0x3F, 0x8B, 0x11];
        byte[] complete = [.. source, .. lengths];
        byte[][] tails = [[], [escape], [0x8B, escape], [0x1E, 0x11, 0x20], [0xF7], [0x1D, seed], [0x16], [0xFF]];
        foreach (var tail in tails)
        {
            byte[] dict = [.. complete, .. tail];
            var entries = CffDictScanner.Scan(dict);
            if (entries is not [var first, var second] || first.Operator != op || second.Operator != 0x11 || first.Start != 0 || first.End != source.Count
                || second.Start != source.Count || second.End != complete.Length || !CffDictScanner.Bytes(dict, second).SequenceEqual(lengths)
                || CffDictScanner.GetInt(dict, first, 0) != value || CffDictScanner.GetInt(dict, second, 0) != seed || CffDictScanner.GetInt(dict, second, 1) != 0x6C + seed)
            {
                return false;
            }

            var reader = new CffDictReader(dict, new double[1]);
            if (!reader.TryRead(out _) || !reader.TryRead(out _) || reader.TryRead(out _) || CffDictScanner.GetInt(tail, new(0, 0, tail.Length), 0) != 0)
            {
                return false;
            }
        }

        return true;
    });
}
