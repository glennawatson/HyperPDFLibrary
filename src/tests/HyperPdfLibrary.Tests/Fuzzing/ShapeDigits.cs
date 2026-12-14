// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Reads a sample number as one digit per shape choice, so successive numbers cover every combination.</summary>
/// <param name="shape">The sample number.</param>
internal sealed class ShapeDigits(long shape)
{
    /// <summary>The digits not yet read.</summary>
    private long _rest = shape;

    /// <summary>Takes the next choice as one of some values.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="values">The values.</param>
    /// <returns>The value.</returns>
    internal T Pick<T>(params T[] values)
    {
        var value = values[(int)(_rest % values.Length)];
        _rest /= values.Length;
        return value;
    }

    /// <summary>Takes the next choice as a flag.</summary>
    /// <returns>The flag.</returns>
    internal bool Flag() => Pick(false, true);

    /// <summary>Takes the next choice as a number in a range.</summary>
    /// <param name="first">The lowest number.</param>
    /// <param name="last">The highest number.</param>
    /// <returns>The number.</returns>
    internal int Range(int first, int last)
    {
        var size = last - first + 1;
        var value = first + (int)(_rest % size);
        _rest /= size;
        return value;
    }
}
