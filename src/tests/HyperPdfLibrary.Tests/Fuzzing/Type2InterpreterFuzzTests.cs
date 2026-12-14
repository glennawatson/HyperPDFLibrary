// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Fonts.Programs;
using HyperPdfLibrary.Tests.Fonts;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks Type 2 charstring operators against equivalent outlines with literal coordinates.</summary>
public sealed class Type2InterpreterFuzzTests
{
    /// <summary>The largest absolute operand, small enough for exact integer products.</summary>
    private const int Limit = 16;

    /// <summary>Boolean operators treat every nonzero number as true, including a negative operand.</summary>
    [Test]
    public void BooleanOperatorsHandleZeroInEitherPosition() => Gen.Byte.Sample(static seed =>
    {
        var magnitude = 1 + (seed % Limit);
        foreach (var left in new[] { 0, -magnitude })
        {
            CheckX(new CharstringWriter(false).Numbers(left).EscapeOp(0x05), left == 0 ? 1 : 0);
            foreach (var right in new[] { 0, magnitude })
            {
                CheckX(new CharstringWriter(false).Numbers(left, right).EscapeOp(0x03), left != 0 && right != 0 ? 1 : 0);
                CheckX(new CharstringWriter(false).Numbers(left, right).EscapeOp(0x04), left != 0 || right != 0 ? 1 : 0);
                CheckX(new CharstringWriter(false).Numbers(left, right).EscapeOp(0x0F), left == right ? 1 : 0);
                CheckX(new CharstringWriter(false).Numbers(left * right, right).EscapeOp(0x0C), right == 0 ? 0 : left);
            }
        }
    });

    /// <summary>Checks arithmetic and comparison results by using them as glyph coordinates.</summary>
    [Test]
    public void ArithmeticProducesLiteralCoordinates() => Gen.Select(Gen.Int[-Limit, Limit], Gen.Int[-Limit, Limit]).Sample(static (left, right) =>
    {
        CheckX(new CharstringWriter(false).Numbers(left).EscapeOp(0x09), Math.Abs(left));
        CheckX(new CharstringWriter(false).Numbers(left).EscapeOp(0x0E), -left);
        CheckX(new CharstringWriter(false).Numbers(left).EscapeOp(0x05), left == 0 ? 1 : 0);
        CheckX(new CharstringWriter(false).Numbers(left * left).EscapeOp(0x1A), Math.Abs(left));
        CheckX(new CharstringWriter(false).Numbers(left, right).EscapeOp(0x0A), left + right);
        CheckX(new CharstringWriter(false).Numbers(left, right).EscapeOp(0x0B), left - right);
        CheckX(new CharstringWriter(false).Numbers(left, right).EscapeOp(0x18), left * right);
        CheckX(new CharstringWriter(false).Numbers(left * right, right).EscapeOp(0x0C), right == 0 ? 0 : left);
        CheckX(new CharstringWriter(false).Numbers(left, right).EscapeOp(0x03), left != 0 && right != 0 ? 1 : 0);
        CheckX(new CharstringWriter(false).Numbers(left, right).EscapeOp(0x04), left != 0 || right != 0 ? 1 : 0);
        CheckX(new CharstringWriter(false).Numbers(left, right).EscapeOp(0x0F), left == right ? 1 : 0);
    });

    /// <summary>Stack rotation, duplication, storage and conditionals preserve operand order.</summary>
    [Test]
    public void StackSelectsExpectedCoordinate() => Gen.Select(Gen.Int[-Limit, Limit], Gen.Int[-Limit, Limit]).Sample(static (a, b) =>
    {
        CheckX(new CharstringWriter(false).Numbers(a, b).EscapeOp(0x1C).EscapeOp(0x12), b);
        CheckX(new CharstringWriter(false).Numbers(a).EscapeOp(0x1B).EscapeOp(0x0A), a + a);
        CheckX(new CharstringWriter(false).Numbers(a, b, 1 + 1, -1).EscapeOp(0x1E).EscapeOp(0x12), b);
        CheckX(new CharstringWriter(false).Numbers(a, b, a, b).EscapeOp(0x16), Math.Min(a, b));
        CheckX(new CharstringWriter(false).Numbers(a, b).EscapeOp(0x14).Numbers(b).EscapeOp(0x15), b >= 0 ? a : 0);
        CheckX(new CharstringWriter(false).Numbers(a, -1).EscapeOp(0x1D).EscapeOp(0x0A), a + a);
        CheckX(new CharstringWriter(false).Numbers(a, Limit).EscapeOp(0x1D).EscapeOp(0x0A), a);
        CheckX(new CharstringWriter(false).EscapeOp(0x17).Numbers(1 + 1).EscapeOp(0x18), 1);
    });

    /// <summary>A program that stops without endchar keeps the path it drew.</summary>
    [Test]
    public void ProgramsWithoutEndcharKeepTheirPath() => Gen.Int[-Limit, Limit].Sample(static x =>
    {
        Span<float> scratch = stackalloc float[CharstringLimits.ScratchSize];
        var interpreter = new Type2Interpreter(default, default, new CffPrivate(default, 0, 0), false, scratch);
        var recorder = new OutlineRecorder();
        interpreter.Run(new CharstringWriter(false).Numbers(x, 0).Op(0x15).Numbers(1, 1).Op(0x05).ToArray(), 0, 0, ref recorder);
        var complete = Outline(new CharstringWriter(false).Numbers(x, 0).Op(0x15).Numbers(1, 1).Op(0x05));
        return recorder.Commands.Count > 0 && complete.Take(recorder.Commands.Count).SequenceEqual(recorder.Commands);
    });

    /// <summary>Short operand stacks and unknown operations leave subsequent path instructions usable.</summary>
    [Test]
    public void ShortStacksDoNotLoseTheNextPath() => Gen.Int[-Limit, Limit].Sample(static x =>
    {
        byte[] operators = [0x05, 0x0A, 0x12, 0x14, 0x15, 0x16, 0x1D, 0x1E, 0x22, 0x23, 0x24, 0x25, 0, 0xFF];
        foreach (var op in operators)
        {
            CheckX(new CharstringWriter(false).EscapeOp(op).Numbers(x), x);
        }

        CheckX(new CharstringWriter(false).EscapeOp(0x1B).Numbers(x).EscapeOp(0x0A), x);
        CheckX(new CharstringWriter(false).Numbers(x, 0, 1).EscapeOp(0x1E), x);
        CheckX(new CharstringWriter(false).Numbers(x, Limit, 1).EscapeOp(0x1E), x);
    });

    /// <summary>Each compact flex path agrees with its pair of cubic Bézier curves.</summary>
    [Test]
    public void FlexMatchesTwoCubics() => Gen.Select(Gen.Int[-Limit, Limit], Gen.Int[-Limit, Limit]).Sample(static (a, b) =>
    {
        CheckFlex(0x22, [a, b, a, b, a, b, a], [a, 0, b, a, b, 0, a, 0, b, -a, a, 0]);
        CheckFlex(0x23, [a, b, a, b, a, b, a, b, a, b, a, b, 0], [a, b, a, b, a, b, a, b, a, b, a, b]);
        CheckFlex(0x24, [a, b, a, b, a, b, a, b, a], [a, b, a, b, a, 0, b, 0, a, b, a, -(b + b + b)]);
        var dx = a + a + a + a + a;
        var dy = b + b + b + b + b;
        var horizontal = Math.Abs(dx) > Math.Abs(dy);
        CheckFlex(0x25, [a, b, a, b, a, b, a, b, a, b, 1], [a, b, a, b, a, b, a, b, a, b, horizontal ? 1 : -dx, horizontal ? -dy : 1]);
    });

    /// <summary>Incomplete moves cannot read unused stack slots or move the next line's start.</summary>
    [Test]
    public void MissingMoveOperandsLeavePositionUnchanged() => Gen.Byte.Sample(static seed =>
    {
        var missing = new CharstringWriter(false).Numbers(seed, seed + 1).EscapeOp(0).Op(0x16).Op(0x04).Numbers(seed).Op(0x15);
        var actual = Outline(missing.Numbers(1, 1).Op(0x05));
        return actual.SequenceEqual(Outline(new CharstringWriter(false).Numbers(1, 1).Op(0x05)));
    });

    /// <summary>Verifies compact drawing instructions against their full relative coordinates.</summary>
    [Test]
    public void CompactCurvesMatchRelativeCoordinates() => Gen.Select(Gen.Int[-Limit, Limit], Gen.Int[-Limit, Limit]).Sample(static (a, b) =>
    {
        CheckPath(0x1A, [a, b, a, b], [0, a, b, a, 0, b]);
        CheckPath(0x1A, [b, a, b, a, b], [b, a, b, a, 0, b]);
        CheckPath(0x1B, [a, b, a, b], [a, 0, b, a, b, 0]);
        CheckPath(0x1B, [b, a, b, a, b], [a, b, b, a, b, 0]);
        CheckPath(0x1E, [a, b, a, b, a], [0, a, b, a, b, a]);
        CheckPath(0x1F, [a, b, a, b, a], [a, 0, b, a, a, b]);
        CheckPath(0x1F, [a, b, a, b, b, a, b, a], [a, 0, b, a, 0, b, 0, b, a, b, a, 0]);
        var cubic = new[] { a, b, a, b, a, b };
        var curveLine = new CharstringWriter(false).Numbers([.. cubic, a, b]).Op(0x18);
        var lineCurve = new CharstringWriter(false).Numbers([a, b, .. cubic]).Op(0x19);
        return Outline(curveLine).SequenceEqual(Outline(new CharstringWriter(false).Numbers(cubic).Op(0x08).Numbers(a, b).Op(0x05)))
            && Outline(lineCurve).SequenceEqual(Outline(new CharstringWriter(false).Numbers(a, b).Op(0x05).Numbers(cubic).Op(0x08)))
            && Outline(new CharstringWriter(false).Op(0x18).Op(0x19)).Count == 0;
    });

    /// <summary>Numeric encodings, reserved operators and subroutine depth respect the charstring stack bounds.</summary>
    [Test]
    public void SubroutinesAndEncodedCoordinates() => Gen.Byte.Sample(static seed =>
    {
        const int smallBiasEnd = 1240;
        const int mediumBiasEnd = 33_900;
        const int fixedScale = 65_536;
        const int largeCoordinate = 2048;
        var x = seed + largeCoordinate;
        var y = -x;
        var moved = Outline(new CharstringWriter(false).Numbers(x).Op(0x16).Numbers(y).Op(0x04).Numbers(1, 1).Op(0x05));
        var expected = Outline(new CharstringWriter(false).Op(0).Numbers(x, 0).Op(0x15).Numbers(0, y).Op(0x15).Numbers(1, 1).Op(0x05));
        var program = new CharstringWriter(false).Numbers(x, 0).Op(0x15).Numbers(y).Op(0x07).Numbers(1, 1).Op(0x06);
        var full = new CharstringWriter(false).Numbers(x, 0).Op(0x15).Numbers(0, y, 1, 0, 0, 1).Op(0x05);
        var raw = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(raw, x * fixedScale);
        CheckX(new CharstringWriter(false).Raw(0xFF).Raw(raw), x);
        var pushed = new CharstringWriter(false).Numbers(x).Numbers(Enumerable.Repeat(seed + 1, CharstringLimits.StackDepth).ToArray());
        for (var i = 1; i < CharstringLimits.StackDepth; i++)
        {
            _ = pushed.EscapeOp(0x12);
        }

        CheckX(pushed, x);
        var call = -Type2Interpreter.Bias(1);
        var recursive = new CharstringWriter(false).Numbers(call).Op(0x0A).Op(0x0B).ToArray();
        var finish = new CharstringWriter(false).Numbers(seed).Op(0x0E).ToArray();
        var bytes = CffProgramTests.Index(recursive, finish);
        var index = CffIndex.Read(bytes, 0, out _);
        var main = new CharstringWriter(false).Op(0x0A).Numbers(seed).Op(0x0A).Numbers(call).Op(0x0A).Numbers(call + 1).Op(0x1D).Numbers(1, 1).Op(0x05);
        var recorder = new OutlineRecorder();
        var interpreter = new Type2Interpreter(bytes, index, new(index, 0, 1), false, new float[CharstringLimits.ScratchSize]);
        interpreter.Run(main.ToArray(), 0, 0, ref recorder);
        return moved.SequenceEqual(expected) && Outline(program).SequenceEqual(Outline(full)) && recorder.Commands.Count == 0 && interpreter.Outcome.Width - (seed + 1) is 0
            && Type2Interpreter.Bias(0) == 0x6B && Type2Interpreter.Bias(smallBiasEnd) == 0x46B && Type2Interpreter.Bias(mediumBiasEnd) == 0x8000;
    });

    /// <summary>Checks a sequence of compact cubics against a full relative cubic instruction.</summary>
    /// <param name="op">The curve operator.</param>
    /// <param name="operands">The compact operands.</param>
    /// <param name="expanded">The full cubic operands.</param>
    /// <exception cref="InvalidOperationException">The outlines differ.</exception>
    private static void CheckPath(byte op, int[] operands, int[] expanded)
    {
        if (!Outline(new CharstringWriter(false).Numbers(operands).Op(op)).SequenceEqual(Outline(new CharstringWriter(false).Numbers(expanded).Op(0x08))))
        {
            throw new InvalidOperationException($"Curve {op} did not match the expanded path.");
        }
    }

    /// <summary>Checks a flex by expanding it into relative cubic segments.</summary>
    /// <param name="op">The flex operator.</param>
    /// <param name="arguments">The compact operands.</param>
    /// <param name="expanded">The relative cubic operands.</param>
    /// <exception cref="InvalidOperationException">The outline differs from the expanded cubics.</exception>
    private static void CheckFlex(byte op, int[] arguments, int[] expanded)
    {
        var actual = new CharstringWriter(false).Numbers(1, 1).Op(0x15).Numbers(arguments).EscapeOp(op);
        var expected = new CharstringWriter(false).Numbers(1, 1).Op(0x15).Numbers(expanded).Op(0x08);
        if (!Outline(actual).SequenceEqual(Outline(expected)))
        {
            throw new InvalidOperationException($"Flex {op} did not draw the expected curves.");
        }
    }

    /// <summary>Reads the top operand as the x coordinate of a move.</summary>
    /// <param name="program">Instructions that compute the operand.</param>
    /// <param name="x">The expected coordinate.</param>
    /// <exception cref="InvalidOperationException">The computed coordinate differs from its literal.</exception>
    private static void CheckX(CharstringWriter program, int x)
    {
        var actual = Outline(program.Numbers(0).Op(0x15).Numbers(1, 1).Op(0x05));
        var expected = Outline(new CharstringWriter(false).Numbers(x, 0).Op(0x15).Numbers(1, 1).Op(0x05));
        if (!actual.SequenceEqual(expected))
        {
            throw new InvalidOperationException($"Expected {string.Join(';', expected)} but got {string.Join(';', actual)}.");
        }
    }

    /// <summary>Runs the charstring and records its outline.</summary>
    /// <param name="program">The glyph program, before endchar.</param>
    /// <returns>The outline commands.</returns>
    private static List<string> Outline(CharstringWriter program)
    {
        Span<float> scratch = stackalloc float[CharstringLimits.ScratchSize];
        var interpreter = new Type2Interpreter(default, default, new CffPrivate(default, 0, 0), false, scratch);
        var recorder = new OutlineRecorder();
        interpreter.Run(program.Op(0x0E).ToArray(), 0, 0, ref recorder);
        return recorder.Commands;
    }
}
