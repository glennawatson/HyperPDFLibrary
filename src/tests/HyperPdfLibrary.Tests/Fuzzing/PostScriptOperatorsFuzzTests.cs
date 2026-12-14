// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Functions;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the calculator's rounding operators on both sides of zero.</summary>
public sealed class PostScriptOperatorsFuzzTests
{
    /// <summary>Binary arithmetic keeps integers only when both operands are integers; comparisons retain operand order.</summary>
    [Test]
    public void ArithmeticCarriesTheOperandTypes() => Gen.Select(Gen.SByte, Gen.SByte).Sample(static (a, b) =>
    {
        var stack = new PostScriptStack(stackalloc PostScriptValue[sizeof(ushort)]);
        foreach (var left in new[] { PostScriptValue.Integer(a), PostScriptValue.Real(a) })
        {
            stack.Push(left);
            PostScriptOperators.Run(PostScriptOpCode.Neg, ref stack);
            if (stack.Pop() != (left with { Number = -a }))
            {
                return false;
            }

            foreach (var right in new[] { PostScriptValue.Integer(b), PostScriptValue.Real(b) })
            {
                foreach (var op in new[] { PostScriptOpCode.Add, PostScriptOpCode.Sub, PostScriptOpCode.Mul, PostScriptOpCode.Le, PostScriptOpCode.Ge, PostScriptOpCode.Lt, PostScriptOpCode.Gt })
                {
                    stack.Push(left);
                    stack.Push(right);
                    PostScriptOperators.Run(op, ref stack);
                    var value = op switch
                    {
                        PostScriptOpCode.Le => PostScriptValue.Boolean(a <= b),
                        PostScriptOpCode.Ge => PostScriptValue.Boolean(a >= b),
                        PostScriptOpCode.Lt => PostScriptValue.Boolean(a < b),
                        PostScriptOpCode.Gt => PostScriptValue.Boolean(a > b),
                        _ => Arithmetic(op, a, b, left.IsInteger && right.IsInteger),
                    };
                    if (stack.Pop() != value || stack.Failed)
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    });

    /// <summary>Duplication leaves two equal operands, and fails on an empty stack.</summary>
    [Test]
    public void DuplicationNeedsAnOperand() => Gen.SByte.Sample(static value =>
    {
        var stack = new PostScriptStack(stackalloc PostScriptValue[sizeof(ushort)]);
        stack.Push(PostScriptValue.Integer(value));
        PostScriptOperators.Run(PostScriptOpCode.Dup, ref stack);
        var copied = stack.Pop() == PostScriptValue.Integer(value) && stack.Pop() == PostScriptValue.Integer(value) && !stack.Failed;
        PostScriptOperators.Run(PostScriptOpCode.Dup, ref stack);
        return copied && stack.Failed;
    });

    /// <summary>An index inside the stack copies that operand; one outside it fails.</summary>
    [Test]
    public void IndexNeedsAnOperandAtThatDepth() => Gen.SByte.Sample(static value =>
    {
        var stack = new PostScriptStack(stackalloc PostScriptValue[sizeof(ushort) + sizeof(ushort)]);
        stack.Push(PostScriptValue.Integer(value));
        stack.Push(PostScriptValue.Integer(0));
        PostScriptOperators.Run(PostScriptOpCode.Index, ref stack);
        var copied = stack.Pop() == PostScriptValue.Integer(value) && !stack.Failed;
        stack.Push(PostScriptValue.Integer(1));
        PostScriptOperators.Run(PostScriptOpCode.Index, ref stack);
        return copied && stack.Failed;
    });

    /// <summary>Sine and cosine take degrees, and a power with a whole exponent is a repeated product.</summary>
    [Test]
    public void TrigonometryAndPowersMatchTheirDefinitions() => Gen.SByte.Sample(static value =>
    {
        const double halfTurn = 180;
        const double tolerance = 1e-9;
        var stack = new PostScriptStack(stackalloc PostScriptValue[sizeof(ushort)]);
        stack.Push(PostScriptValue.Integer(value));
        PostScriptOperators.Run(PostScriptOpCode.Sin, ref stack);
        var sine = Math.Abs(stack.Pop().Number - Math.Sin(value * Math.PI / halfTurn)) < tolerance;
        stack.Push(PostScriptValue.Integer(value));
        PostScriptOperators.Run(PostScriptOpCode.Cos, ref stack);
        var cosine = Math.Abs(stack.Pop().Number - Math.Cos(value * Math.PI / halfTurn)) < tolerance;
        stack.Push(PostScriptValue.Integer(value));
        stack.Push(PostScriptValue.Integer(1 + 1));
        PostScriptOperators.Run(PostScriptOpCode.Exp, ref stack);
        return sine && cosine && Math.Abs(stack.Pop().Number - (value * value)) < tolerance && !stack.Failed;
    });

    /// <summary>Division gives a real quotient, and a zero divisor fails the program.</summary>
    [Test]
    public void DivisionFailsOnlyForAZeroDivisor() => Gen.Select(Gen.SByte, Gen.SByte[1, sbyte.MaxValue]).Sample(static (dividend, divisor) =>
    {
        var stack = new PostScriptStack(stackalloc PostScriptValue[sizeof(ushort)]);
        stack.Push(PostScriptValue.Integer(dividend));
        stack.Push(PostScriptValue.Integer(divisor));
        PostScriptOperators.Run(PostScriptOpCode.Div, ref stack);
        var quotient = stack.Pop() == PostScriptValue.Real((double)dividend / divisor) && !stack.Failed;
        stack.Push(PostScriptValue.Integer(dividend));
        stack.Push(PostScriptValue.Integer(0));
        PostScriptOperators.Run(PostScriptOpCode.Div, ref stack);
        return quotient && stack.Failed;
    });

    /// <summary>Ceiling, floor and truncation change the value but preserve its numeric type.</summary>
    [Test]
    public void RoundingKeepsTheNumericType() => Gen.Select(Gen.SByte, Gen.Bool).Sample(static (number, integer) =>
    {
        var input = integer ? PostScriptValue.Integer(number) : PostScriptValue.Real(number / (double)sizeof(ushort));
        var stack = new PostScriptStack(stackalloc PostScriptValue[1]);
        foreach (var op in new[] { PostScriptOpCode.Ceiling, PostScriptOpCode.Floor, PostScriptOpCode.Truncate })
        {
            stack.Push(input);
            PostScriptOperators.Run(op, ref stack);
            var expected = op switch
            {
                PostScriptOpCode.Ceiling => Math.Ceiling(input.Number),
                PostScriptOpCode.Floor => Math.Floor(input.Number),
                _ => Math.Truncate(input.Number),
            };
            if (stack.Pop() != (input with { Number = expected }) || stack.Failed)
            {
                return false;
            }
        }

        return true;
    });

    /// <summary>Computes the expected result for the generated small operands, which cannot overflow an integer.</summary>
    /// <param name="op">The arithmetic operator.</param>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <param name="integer">Whether both operands are integers.</param>
    /// <returns>The expected typed result.</returns>
    private static PostScriptValue Arithmetic(PostScriptOpCode op, int left, int right, bool integer)
    {
        var result = op switch { PostScriptOpCode.Add => left + right, PostScriptOpCode.Sub => left - right, _ => left * right };
        return integer ? PostScriptValue.Integer(result) : PostScriptValue.Real(result);
    }
}
