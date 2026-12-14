// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Structure;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that a repeated cross-reference offset cannot form a traversal cycle.</summary>
public sealed class XrefWalkFuzzTests
{
    /// <summary>Queuing visits uses stack order. Visiting an offset twice counts it once, and releasing a walk clears both collections.</summary>
    [Test]
    public void WalkTracksDistinctOffsetsInStackOrder() =>
        Gen.Byte.Array[0, FuzzInputs.MaximumTokens].Sample(static offsets =>
        {
            var walk = default(XrefWalk);
            try
            {
                HashSet<long> visited = [];
                foreach (var offset in offsets)
                {
                    walk.Push(offset);
                    if (walk.TryVisit(offset) != visited.Add(offset))
                    {
                        return false;
                    }
                }

                for (var index = offsets.Length - 1; index >= 0; index--)
                {
                    if (!walk.TryPop(out var offset) || offset != offsets[index] || walk.TryVisit(offset))
                    {
                        return false;
                    }
                }

                return !walk.TryPop(out _) && walk.Visited == visited.Count;
            }
            finally
            {
                walk.Release();
            }
        });
}
