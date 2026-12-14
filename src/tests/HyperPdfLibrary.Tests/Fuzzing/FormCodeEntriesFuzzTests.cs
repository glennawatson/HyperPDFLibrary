// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that merging results from overlapping character searches preserves the first encoding for each character.</summary>
public sealed class FormCodeEntriesFuzzTests
{
    /// <summary>A duplicate search returns the existing snapshot, and a partially overlapping search leaves the original unchanged.</summary>
    [Test]
    public void MergingCodeSearchesDoesNotOverwriteKnownCharacters() =>
        Gen.Select(Gen.Byte, Gen.Byte).Sample(static (first, second) =>
        {
            var original = new FormCode(first, 1);
            var added = new FormCode(second, 1);
            var middle = first + 1;
            var known = FormCodeEntries.Empty.With([middle], [original]);
            var merged = known.With([first, middle, middle + 1], [added, default, default]);
            return ReferenceEquals(known, known.With([middle], [default]))
                && !known.TryGet(first, out _)
                && merged.TryGet(first, out var left) && left == added
                && merged.TryGet(middle, out var centre) && centre == original
                && merged.TryGet(middle + 1, out var missing) && missing == default;
        });
}
