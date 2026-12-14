// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Rendering;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks both ends of the picture cache against a list in oldest-first order.</summary>
public sealed class PagePictureEntriesFuzzTests
{
    /// <summary>A sequence long enough to grow the overflow storage more than once.</summary>
    private const int Depth = 19;

    /// <summary>Addition, removal and reuse preserve reference identity and order.</summary>
    [Test]
    public void EditsMatchAList() => Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, prepend) =>
    {
        var actual = default(PagePictureEntries);
        var expected = new List<PagePictures>();
        actual.Clear();
        actual.RemoveFirst(0);
        try
        {
            _ = actual[0];
            return false;
        }
        catch (InvalidOperationException)
        {
            // No picture occupies the inline slot.
        }

        for (var n = 0; n < Depth; n++)
        {
            var picture = new PagePictures(n, seed);
            if (prepend)
            {
                actual.AddOldest(picture);
                expected.Insert(0, picture);
            }
            else
            {
                actual.Add(picture);
                expected.Add(picture);
            }

            if (!Matches(actual, expected))
            {
                return false;
            }
        }

        var index = 1 + (seed % (Depth - 1));
        actual.RemoveAt(index);
        expected.RemoveAt(index);
        actual.RemoveAt(0);
        expected.RemoveAt(0);
        var prefix = seed % expected.Count;
        actual.RemoveFirst(prefix);
        expected.RemoveRange(0, prefix);
        if (!Matches(actual, expected))
        {
            return false;
        }

        actual.RemoveFirst(actual.Count);
        var last = new PagePictures(seed, seed);
        actual.AddOldest(last);
        return actual.Count == 1 && actual[0] == last;
    });

    /// <summary>Compares every slot to the reference sequence.</summary>
    /// <param name="actual">The compact cache.</param>
    /// <param name="expected">The reference sequence.</param>
    /// <returns>Whether both sequences agree.</returns>
    private static bool Matches(PagePictureEntries actual, List<PagePictures> expected) =>
        actual.Count == expected.Count && expected.Select((picture, index) => actual[index] == picture).All(static same => same);
}
