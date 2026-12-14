// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Embedding;
using HyperPdfLibrary.Fonts.Programs;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks subroutine reachability and accented-character operands in compact font programs.</summary>
public sealed class CffSubrWalkerFuzzTests
{
    /// <summary>The operand bias changes at the two CFF subroutine-count boundaries.</summary>
    [Test]
    public void BiasFollowsIndexCount() => Gen.Byte.Sample(static delta =>
    {
        const int medium = 1240;
        const int large = 33_900;
        const int mediumBias = 1131;
        return CffSubrWalker.Bias(medium - 1 - delta) == 0x6B && CffSubrWalker.Bias(medium + delta) == mediumBias
            && CffSubrWalker.Bias(large - delta - 1) == mediumBias && CffSubrWalker.Bias(large + delta) == 0x8000;
    });

    /// <summary>Hints, flex and returns leave only the correct endchar operands; local and global calls keep the routines that actually run.</summary>
    [Test]
    public void OperatorsRetainTheRequiredSubroutines() => Gen.Byte.Sample(static seed =>
    {
        var code = new List<byte> { 0, 0x02, 0x05, 0x18, 0x1F };
        foreach (var op in new byte[] { 1, 0x03, 0x12, 0x17 })
        {
            code.AddRange([0x8B, 0x8B, op]);
        }

        code.AddRange([0x13, 0x0E, 0x14, 0x0E, 0x8B, 0x0C, (byte)(0x22 + (seed % sizeof(uint))), 0x20, 0x0A]);
        code.AddRange([0xF7, seed, 0xFB, seed, 0x1C, 0, seed, 0xFF, 0, seed, 0, 0, 0x0E, 0x0C, 0]);
        var walker = Walk([.. code], [0x21, 0x1D, 0x0B]);
        return !walker.KeepAll && walker.HasAccent && walker.AnyAccent && walker.BaseCode == seed && walker.AccentCode == seed
            && walker.IsLocalUsed(0, 0) && !walker.IsLocalUsed(0, 1) && !walker.IsGlobalUsed(0) && walker.IsGlobalUsed(1);
    });

    /// <summary>Missing operands, recursion and computed calls keep all subroutines; an out-of-range literal target keeps none.</summary>
    [Test]
    public void UnresolvedCallsKeepAll() => Gen.Byte.Sample(static seed =>
    {
        var arithmetic = Walk([0x0C, (byte)(seed % 0x20)], [0x0B]);
        var recursive = Walk([0x20, 0x0A], [0x20, 0x0A]);
        var empty = Walk([0x1D], [0x0B]);
        var invalid = Walk([0x8B, 0x0A, 0x0E], [0x0B]);
        return arithmetic.KeepAll && recursive.KeepAll && empty.KeepAll && empty.IsGlobalUsed(0) && arithmetic.IsLocalUsed(0, 0)
            && !invalid.KeepAll && !invalid.IsLocalUsed(0, 0) && !invalid.HasAccent;
    });

    /// <summary>Builds a face with one glyph and two entries each in the local and global subroutine tables.</summary>
    /// <param name="glyph">The glyph program.</param>
    /// <param name="local">The body of the first local subroutine.</param>
    /// <returns>The walker after it has followed the glyph.</returns>
    private static CffSubrWalker Walk(byte[] glyph, byte[] local)
    {
        byte[] data = [.. CffWriting.SingleIndex(glyph), .. CffWriting.Index([local, [0x0B]]), .. CffWriting.Index([[0x0B], [0x0B]])];
        var chars = CffIndex.Read(data, 0, out var at);
        var locals = CffIndex.Read(data, at, out at);
        var globals = CffIndex.Read(data, at, out _);
        var face = new CffFace(data, false, chars, globals, default, [0], [], [new([], [], locals)], [], [], []);
        var walker = new CffSubrWalker(face);
        walker.Walk(0);
        return walker;
    }
}
