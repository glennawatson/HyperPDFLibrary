// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using HyperPdfLibrary.Graphics.Functions;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks calculator functions with integer, real, boolean, stack and conditional operators.</summary>
public sealed class PostScriptFunctionFuzzTests
{
    /// <summary>The bits of a PostScript integer.</summary>
    private const int Bits = 32;

    /// <summary>The maximum nesting and instruction counts accepted by the reader.</summary>
    private const int Nesting = 64;

    /// <summary>One more instruction than the maximum program.</summary>
    private const int LongProgram = (1 << 16) + 1;

    /// <summary>Absolute value and conversion handle both signs. Half steps round up, while conversion truncates toward zero.</summary>
    [Test]
    public void RealAndIntegerArithmeticAgreeWithCalculatorRules() => Gen.Byte.Sample(static value =>
    {
        var above = value + 1;
        return Evaluate($"{{ abs {value} mul }}", -above) - (value * above) is 0
            && Evaluate($"{{ pop {above} {value} sub }}", 0) is 1 && Evaluate($"{{ pop {above} cvr {value} sub }}", 0) is 1
            && Evaluate($"{{ pop {above} {value} cvr sub }}", 0) is 1
            && Evaluate($"{{ pop {value} {above} mul }}", 0) - (value * above) is 0
            && Evaluate($"{{ pop -{value}.5 round }}", 0) + value is 0 && Evaluate($"{{ pop -{value}.5 cvi }}", 0) + value is 0
            && Evaluate("{ pop 180 cos }", 0) is -1 && Evaluate("{ pop true 1 ne }", 0) is 1
            && Evaluate($"{{ pop {value} {value} ne }}", 0) is 0 && Evaluate($"{{ pop {above} {value} ne }}", 0) is 1;
    });

    /// <summary>Logical shifts discard bits that leave the word and shift zeros in from either side.</summary>
    [Test]
    public void ShiftsDoNotSignExtendOrWrap() => Gen.Select(Gen.Int, Gen.Int[-Bits, Bits]).Sample(static (value, shift) =>
    {
        var expected = value;
        for (var bit = 0; bit < Math.Abs(shift); bit++)
        {
            expected = shift < 0 ? expected >>> 1 : expected << 1;
        }

        return Evaluate($"{{ pop {value} {shift} bitshift }}", value) - (float)expected is 0
            && Evaluate($"{{ pop {value} {int.MinValue} bitshift }}", value) is 0 && Evaluate($"{{ pop {value} {int.MaxValue} bitshift }}", value) is 0;
    });

    /// <summary>Conditionals, comments, rotations and integer division agree with independent arithmetic.</summary>
    [Test]
    public void OperatorsRespectStackOrder() => Gen.Select(Gen.Byte, Gen.Byte, Gen.Bool).Sample(static (left, right, take) =>
    {
        var divisor = right + 1;
        var conditional = $"{{ % a comment\r\npop {(take ? "true" : "false")} {{ {left} }} {{ {right} }} ifelse }}";
        var instructions = $"{{ pop {left} {divisor} idiv {left} {divisor} mod add }}";
        var stack = $"{{ pop {left} {right} 2 1 roll exch pop }}";
        return Evaluate(conditional, 0) - (take ? left : right) is 0 && Evaluate(instructions, 0) - ((left / divisor) + (left % divisor)) is 0
            && Evaluate(stack, 0) - left is 0 && Evaluate($"{{ pop {left} -1 mod", 0) is 0 && Evaluate("{ pop 10 log }", 0) is 1;
    });

    /// <summary>Checks coercion, bit operations, comparisons and angles in each quadrant.</summary>
    [Test]
    public void TypedOperandsAndAngles() => Gen.Byte.Sample(static seed =>
    {
        const int quarterTurn = 90;
        var n = seed + 1;
        return Evaluate($"{{ {n} exch sub }}", 1) - seed is 0 && Evaluate($"{{ {n} exch mul }}", 1) - n is 0
            && Evaluate($"{{ pop {n} not }}", 0) - ~n is 0 && Evaluate("{ pop false not true and }", 0) is 1
            && Evaluate("{ pop true true xor }", 0) is 0 && Evaluate("{ pop true 0 or }", 0) is 1
            && Evaluate("{ pop true 1 eq }", 0) is 0 && Evaluate($"{{ pop {n} {seed} eq }}", 0) is 0
            && Evaluate($"{{ pop {seed} {n} lt }}", 0) is 1 && Evaluate($"{{ pop 0 {n} atan }}", 0) is 0
            && Evaluate($"{{ pop {n} 0 atan }}", 0) is quarterTurn && Evaluate($"{{ pop {-n} 0 atan }}", 0) - (quarterTurn + quarterTurn + quarterTurn) is 0;
    });

    /// <summary>Invalid stack operations and undefined arithmetic return the low output bound rather than a partial value.</summary>
    [Test]
    public void FailureUsesLowerRange() => Gen.Byte.Sample(static extra =>
    {
        var overflow = string.Join(' ', Enumerable.Repeat("1", byte.MaxValue + extra));
        string[] programs =
        [
            "1 0 div", "1 0 idiv", "-2147483648 -1 idiv", "1 0 mod", "0 ln", "-1 sqrt", "0 0 atan",
            "0 index", "-1 copy", "5 copy", "1 5 roll", "-1 0 roll", "pop", overflow, "1 2 3 3 copy pop pop pop pop pop pop",
        ];
        return Array.TrueForAll(programs, static program => Evaluate($"{{ pop {program} }}", 0) is float.MinValue);
    });

    /// <summary>Only valid procedures compile, with bounded nesting and code size.</summary>
    [Test]
    public void InvalidProceduresAreRejected() => Gen.Byte.Sample(static value =>
    {
        string[] programs = ["word", "{ (", "{ {", "{ { 0 } bogus }", "{ { 0 } {", "{ { 0 } { 1 } }", "{ { 0 } { 1 } if }", new('{', Nesting + 1 + 1)];
        var number = $"{{ pop {value} % comment to EOF";
        return Array.TrueForAll(programs, static syntax => Compile(syntax) is null) && Compile(number) is not null
            && Compile("{ pop 2147483648 -2147483649 1.5 1e3 true { 1 } if }") is not null;
    });

    /// <summary>Adding operands beyond the instruction bound does not produce truncated executable code.</summary>
    [Test]
    public void OversizedProgramsDoNotCompile() => Gen.Byte.Sample(
        static extra => Compile($"{{{string.Join(' ', Enumerable.Repeat("0", LongProgram + extra))}}}") is null,
        iter: 1);

    /// <summary>Compiles a calculator procedure.</summary>
    /// <param name="text">PostScript source.</param>
    /// <returns>The instructions, or null when invalid.</returns>
    private static PostScriptInstruction[]? Compile(string text) => PostScriptCompiler.Compile(Encoding.ASCII.GetBytes(text));

    /// <summary>Evaluates a calculator program with the full single precision output range.</summary>
    /// <param name="text">The calculator program.</param>
    /// <param name="input">The initial operand.</param>
    /// <returns>The output or its low bound on execution failure.</returns>
    private static float Evaluate(string text, float input)
    {
        var dictionary = PdfFunctionFuzzTests.Value("<< /FunctionType 4 /Domain [-2147483648 2147483647] >>").AsDictionary()!;
        dictionary.Set(KnownName.Range, PdfValue.FromArray(PdfArray.FromNumbers(null, [float.MinValue, float.MaxValue])));
        var function = PdfFunction.Parse(PdfValue.FromStream(new(dictionary, Encoding.ASCII.GetBytes(text))))!;
        Span<float> output = stackalloc float[1];
        function.Evaluate([input], output);
        return output[0];
    }
}
