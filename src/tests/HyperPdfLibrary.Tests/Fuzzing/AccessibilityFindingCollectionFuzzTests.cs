// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Accessibility;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that capped accessibility reports count omitted findings and release all data between reports.</summary>
public sealed class AccessibilityFindingCollectionFuzzTests
{
    /// <summary>Each code has an independent cap, while the detached counts retain every finding.</summary>
    [Test]
    public void CappingDoesNotLoseCountsOrLeakFindings() =>
        Gen.Select(Gen.Enum<PdfAccessibilityCode>(), Gen.Int[1, AccessibilityFindings.MaxFindingsPerCode + 1], Gen.Bool).Sample(static (candidate, count, indirect) =>
        {
            var code = candidate == PdfAccessibilityCode.None ? PdfAccessibilityCode.NotMarked : candidate;
            var pools = new ScratchPools();
            var state = AccessibilityFindingCollection.Rent(pools);
            var id = indirect ? new PdfObjectId(1, 0) : default;
            for (var i = 0; i < count; i++)
            {
                AccessibilityFindingCollection.Add(state, code, i, id);
            }

            var counts = AccessibilityFindingCollection.GetCounts(state);
            var retained = state.Findings.Count;
            var located = state.Findings.TrueForAll(row => row.ElementId.HasValue == indirect && row.Message == PdfAccessibilityMessages.For(code));
            AccessibilityFindingCollection.Release(pools, state);
            var next = AccessibilityFindingCollection.Rent(pools);
            var empty = next.Findings.Count == 0 && AccessibilityFindingCollection.GetCounts(next).Length == 0;
            AccessibilityFindingCollection.Release(pools, next);
            return empty && located && counts is [var total] && total.Code == code && total.Count == count
                && retained == Math.Min(count, AccessibilityFindings.MaxFindingsPerCode) && PdfAccessibilityMessages.For((PdfAccessibilityCode)(-1)).Length == 0;
        });
}
