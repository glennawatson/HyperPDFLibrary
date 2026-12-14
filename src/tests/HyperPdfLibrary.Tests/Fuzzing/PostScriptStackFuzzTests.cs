// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Graphics.Functions;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks bounded calculator stacks and conversion at the signed integer limits.</summary>
public sealed class PostScriptStackFuzzTests
{
    /// <summary>The largest test stack.</summary>
    private const int MaxDepth = 10;

    /// <summary>Reading, duplicating and rotating operands preserves each value's kind and number.</summary>
    [Test]
    public void OperandsRetainOrder() => Gen.Select(Gen.Int[1, MaxDepth], Gen.Int).Sample(static (count, shift) =>
    {
        var storage = new PostScriptValue[count + count];
        var stack = new PostScriptStack(storage);
        for (var i = 0; i < count; i++)
        {
            stack.Push(PostScriptValue.Integer(i));
        }

        stack.Copy(count);
        stack.Roll(count, shift);
        var expected = Enumerable.Range(0, count).ToList();
        var rotated = ((shift % count) + count) % count;
        var cut = count - rotated;
        expected.AddRange(Enumerable.Range(cut, rotated));
        expected.AddRange(Enumerable.Range(0, cut));
        if (stack.Peek(-1) != default || stack.Peek(stack.Count) != default || stack.Peek(0).Number - expected[^1] is not 0)
        {
            return false;
        }

        stack.Roll(0, shift);
        for (var i = expected.Count - 1; i >= 0; i--)
        {
            if (stack.PopInteger() != expected[i])
            {
                return false;
            }
        }

        return !stack.Failed && stack.Count == 0 && stack.Pop() == default && stack.Failed;
    });

    /// <summary>An invalid copy, roll or push marks the stack without changing the existing operands.</summary>
    [Test]
    public void CapacityAndSaturation() => Gen.Byte.Sample(static value =>
    {
        Span<PostScriptValue> storage = stackalloc PostScriptValue[1];
        var stack = new PostScriptStack(storage);
        stack.Push(PostScriptValue.Real(value));
        stack.Copy(1);
        var overflow = stack.Failed && stack.Count == 1;
        stack = new(storage);
        stack.Roll(-1, value);
        var negative = stack.Failed && stack.Count == 0;
        stack = new(storage);
        stack.Roll(1, value);
        return overflow && negative && stack.Failed && PostScriptStack.Saturate(double.NaN) == 0
            && PostScriptStack.Saturate(double.NegativeInfinity) == int.MinValue && PostScriptStack.Saturate(double.PositiveInfinity) == int.MaxValue;
    });
}
