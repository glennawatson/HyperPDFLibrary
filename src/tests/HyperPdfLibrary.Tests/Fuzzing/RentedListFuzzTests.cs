// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Optimizing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that pooled optimizer lists maintain insertion order when growing and clearing.</summary>
public sealed class RentedListFuzzTests
{
    /// <summary>Growing, inserting and clearing behave like a list for both managed references and byte values.</summary>
    [Test]
    public void CollectedRangesAndInsertionsStayOrdered() =>
        Gen.Select(FuzzInputs.Bytes, Gen.Byte).Sample(static (bytes, index) =>
            Check(bytes, index, index) && Check(Array.ConvertAll(bytes, static b => $"{b}"), $"{index}", index));

    /// <summary>Applies the same sequence of edits to an ordinary list and a pooled one.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="values">The values collected from the page.</param>
    /// <param name="marker">An entry to insert.</param>
    /// <param name="offset">The insertion index before reducing it to the list's size.</param>
    /// <returns>Whether the lists have identical elements after the edits.</returns>
    private static bool Check<T>(T[] values, T marker, int offset)
    {
        var rented = default(RentedList<T>);
        try
        {
            if (!rented.Span.IsEmpty)
            {
                return false;
            }

            var expected = new List<T> { marker };
            rented.Add(marker);
            expected.AddRange(values);
            rented.AddRange(values);
            var index = offset % (expected.Count + 1);
            expected.Insert(index, marker);
            rented.Insert(index, marker);
            if (!rented.Span.SequenceEqual(expected.ToArray()) || !EqualityComparer<T>.Default.Equals(marker, rented[index]))
            {
                return false;
            }

            rented.Clear();
            rented.AddRange([]);
            return rented.Count == 0 && rented.Span.IsEmpty;
        }
        finally
        {
            rented.Dispose();
        }
    }
}
