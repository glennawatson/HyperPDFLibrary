// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Type 1 operand stacks, subroutine flow and relative path instructions against their literal forms.</summary>
public sealed class Type1InterpreterFuzzTests
{
    /// <summary>Horizontal and vertical moves, lines and compact curves produce the same points as full relative instructions.</summary>
    [Test]
    public void CompactPathsMatchRelativePaths() => Gen.Select(Gen.Byte, Gen.Byte).Sample(static (x, y) =>
    {
        var compact = new CharstringWriter(true).Numbers(x).Op(0x16).Numbers(y).Op(0x04).Numbers(x).Op(0x06).Numbers(y).Op(0x07)
            .Numbers(x, 1, -1, y).Op(0x1E).Numbers(y, -1, 1, x).Op(0x1F);
        var expanded = new CharstringWriter(true).Numbers(x, 0).Op(0x15).Numbers(0, y).Op(0x15).Numbers(x, 0).Op(0x05).Numbers(0, y).Op(0x05)
            .Numbers(0, x, 1, -1, y, 0).Op(0x08).Numbers(y, 0, -1, 1, 0, x).Op(0x08);
        return Outline(compact).SequenceEqual(Outline(expanded));
    });

    /// <summary>Flex emits two cubics only after seven points. Extra flex moves do not replace the controls.</summary>
    [Test]
    public void FlexUsesSixCurvePoints() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (step, complete) =>
    {
        var flex = new CharstringWriter(true).Numbers(0, 0).Op(0x15).Numbers(0, 1).EscapeOp(0x10);
        var literal = new CharstringWriter(true).Numbers(0, 0).Op(0x15);
        _ = flex.Numbers(0, 0).Op(0x15);
        var moves = complete ? 0x08 : sizeof(uint);
        for (var i = 0; i < moves; i++)
        {
            _ = flex.Numbers(step, 1).Op(0x15);
        }

        _ = flex.Numbers(0, step, 1, 0x03, 0).EscapeOp(0x10);
        if (complete)
        {
            _ = literal.Numbers(step, 1, step, 1, step, 1).Op(0x08).Numbers(step, 1, step, 1, step, 1).Op(0x08);
        }

        return Outline(flex).SequenceEqual(Outline(literal));
    });

    /// <summary>Discarded operands and unknown calls cannot displace the saved result. Division handles missing and zero divisors.</summary>
    [Test]
    public void OperandStacksKeepTheirBounds() => Gen.Byte.Sample(static seed =>
    {
        const int resultDepth = 24;
        var values = Enumerable.Range(seed, resultDepth + 1).ToArray();
        var saved = new CharstringWriter(true).EscapeOp(0x10).Numbers(0, 0).EscapeOp(0x10).EscapeOp(0x21).EscapeOp(0x0C)
            .Numbers(values).Numbers(values.Length, 0x03).EscapeOp(0x10).EscapeOp(0x11).Op(0x06);
        var literal = new CharstringWriter(true).Numbers(seed + resultDepth - 1, 0).Op(0x05);
        var arithmetic = new CharstringWriter(true).EscapeOp(0x11).Numbers(seed).EscapeOp(0x0C).Op(0x06).Numbers(seed, 0).EscapeOp(0x0C).Op(0x06)
            .Numbers(seed + seed, sizeof(ushort)).EscapeOp(0x0C).Op(0x06);
        var divisions = new CharstringWriter(true).Numbers(0).Op(0x06).Numbers(0).Op(0x06).Numbers(seed).Op(0x06);
        var full = new CharstringWriter(true).Numbers(seed).Numbers(Enumerable.Repeat(1, CharstringLimits.StackDepth).ToArray()).Op(0x06);
        return Outline(saved).SequenceEqual(Outline(literal)) && Outline(arithmetic).SequenceEqual(Outline(divisions))
            && Outline(full).SequenceEqual(Outline(new CharstringWriter(true).Numbers(seed).Op(0x06)));
    });

    /// <summary>A return resumes the caller, but an end inside a subroutine finishes the glyph. A recursive call is bounded.</summary>
    [Test]
    public void SubroutineEndStopsTheCaller() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (width, stop) =>
    {
        var code = new CharstringWriter(true).Numbers(0).Op(0x0A).Op(0x0B).ToArray();
        var metrics = new CharstringWriter(true).Numbers(0, 1, width, 0).EscapeOp(0x07).Op(stop ? 0x0E : 0x0B).ToArray();
        var main = new CharstringWriter(true).Op(0x0A).Numbers(-1).Op(0x0A).Numbers(0).Op(0x0A).Numbers(1).Op(0x0A).Op(0x07).EscapeOp(0x06);
        var interpreter = new Type1Interpreter([.. code, .. metrics], [new(0, code.Length), new(code.Length, metrics.Length)], default, false, new float[Type1Interpreter.ScratchSize]);
        var recorder = new OutlineRecorder();
        interpreter.Run(main.ToArray(), ref recorder);
        return FuzzInputs.Near(interpreter.Outcome.Width, width) && !interpreter.Outcome.HasSeac && recorder.Contours == (stop ? 0 : 1);
    });

    /// <summary>Runs a glyph, closing any contour still open at the end of its bytes.</summary>
    /// <param name="program">The glyph instructions.</param>
    /// <returns>The recorded drawing commands.</returns>
    private static List<string> Outline(CharstringWriter program)
    {
        var interpreter = new Type1Interpreter(default, default, default, false, new float[Type1Interpreter.ScratchSize]);
        var recorder = new OutlineRecorder();
        interpreter.Run(program.ToArray(), ref recorder);
        return recorder.Commands;
    }
}
