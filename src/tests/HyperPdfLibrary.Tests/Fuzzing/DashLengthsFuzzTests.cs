// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks dash lengths as value keys and as operands for the PDF dash operator.</summary>
public sealed class DashLengthsFuzzTests
{
    /// <summary>Equivalent floating-point values, including signed zero and NaN, must hash alike.</summary>
    [Test]
    public void EqualPatternsShareHashCodes() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, nan) =>
    {
        var first = default(DashLengths);
        var second = default(DashLengths);
        first.SetFirst(nan ? float.NaN : 0F);
        second.SetFirst(nan ? BitConverter.Int32BitsToSingle(0x7FC00000 | seed) : -0F);
        first[1] = seed;
        second[1] = seed;
        var different = second;
        different[1] += 1;
        return first == second && first != different && first.Equals((object)second) && !first.Equals((object)different)
            && !first.Equals(null) && first.GetHashCode() == second.GetHashCode() && BitConverter.SingleToInt32Bits(first.GetFirst()) == BitConverter.SingleToInt32Bits(first[0]);
    });

    /// <summary>Applying a pattern emits only the requested prefix and always uses zero phase.</summary>
    [Test]
    public void AppliesTheSpecifiedPrefix() => Gen.Byte.Array[0, PaintStroke.MaxDashes].Sample(static bytes =>
    {
        var lengths = default(DashLengths);
        var expected = Array.ConvertAll(bytes, static b => (float)b);
        expected.CopyTo((Span<float>)lengths);
        var actual = default(PdfContentBuilder);
        var reference = default(PdfContentBuilder);
        try
        {
            DashLengths.Apply(ref actual, lengths, bytes.Length);
            reference.SetDash(expected, 0);
            return actual.WrittenSpan.SequenceEqual(reference.WrittenSpan);
        }
        finally
        {
            actual.Dispose();
            reference.Dispose();
        }
    });
}
