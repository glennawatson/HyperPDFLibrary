// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the linearization writer's bit set against an ordered set of object numbers.</summary>
public sealed class PooledBitsFuzzTests
{
    /// <summary>A duplicated object number occurs once and copying appends numbers in ascending order.</summary>
    [Test]
    public void SetMembersAreSortedAndUnique() =>
        FuzzInputs.Bytes.Sample(static numbers =>
        {
            var bits = default(PooledBits);
            var output = default(PooledInts);
            try
            {
                bits.Rent(byte.MaxValue + 1);
                var expected = new SortedSet<int>();
                foreach (var number in numbers)
                {
                    if (bits.Add(number) != expected.Add(number) || !bits.Contains(number))
                    {
                        return false;
                    }
                }

                bits.CopyTo(ref output);
                if (!output.Span.SequenceEqual(expected.ToArray()))
                {
                    return false;
                }

                bits.Clear();
                output.Clear();
                bits.CopyTo(ref output);
                return output.Count == 0 && !bits.Contains(0);
            }
            finally
            {
                output.Dispose();
                bits.Dispose();
            }
        });
}
