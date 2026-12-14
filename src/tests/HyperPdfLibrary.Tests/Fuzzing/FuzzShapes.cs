// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Builds generators whose shape choices are taken in turn while the other values stay random.</summary>
internal static class FuzzShapes
{
    /// <summary>
    /// Makes a generator that walks every combination of the shape choices, one per sample, so a run builds each shape
    /// instead of leaving it to chance.
    /// </summary>
    /// <typeparam name="T">The generated type.</typeparam>
    /// <param name="build">Takes the shape choices from the digits and returns the generator for the other values.</param>
    /// <returns>The generator.</returns>
    internal static Gen<T> Cycle<T>(Func<ShapeDigits, Gen<T>> build)
    {
        var counter = new ShapeCounter();
        return Gen.Int.SelectMany(_ => build(new(counter.Take())));
    }

    /// <summary>Makes a number on one side of zero: the edge itself for a sign of -1 or 0, and any positive number for 1.</summary>
    /// <param name="sign">-1, 0 or 1.</param>
    /// <param name="maximum">The largest positive number.</param>
    /// <returns>The generator.</returns>
    internal static Gen<int> Signed(int sign, int maximum) => sign > 0 ? Gen.Int[1, maximum] : Gen.Const(sign);

    /// <summary>Numbers the samples of one generator.</summary>
    private sealed class ShapeCounter
    {
        /// <summary>The last number handed out.</summary>
        private long _last = -1;

        /// <summary>Takes the next number.</summary>
        /// <returns>The number.</returns>
        internal long Take() => Interlocked.Increment(ref _last);
    }
}
