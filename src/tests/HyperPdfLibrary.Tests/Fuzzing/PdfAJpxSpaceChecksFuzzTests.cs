// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks when a JP2 colour specification supplies an ICC profile to the PDF/A rules.</summary>
public sealed class PdfAJpxSpaceChecksFuzzTests
{
    /// <summary>PDF/A-4 checks the first direct CMYK profile but does not count the same direct use twice.</summary>
    [Test]
    public void DirectCmykProfilesAreCheckedOnFirstUse() =>
        Gen.Byte.Sample(static signature =>
        {
            const int channels = 4;
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA4, budget.Token));
            var space = new PdfAJpxSpace(KnownName.ICCBased, channels, [signature]);
            PdfAJpxSpaceChecks.Visit(state, space, default);
            PdfAJpxSpaceChecks.Visit(state, space, default);
            return state.Context.FailureOf(PdfARule.IccInputProfile)?.Count == 1;
        });

    /// <summary>Only an ICC-based specification has a profile to check. A direct four-channel space is checked once.</summary>
    [Test]
    public void MalformedEmbeddedProfileIsCountedByColourFamily() =>
        Gen.Select(Gen.OneOf(KnownName.DeviceCMYK, KnownName.Lab, KnownName.ICCBased), Gen.Bool, Gen.Bool, Gen.Bool).Sample(
            static (family, cmyk, embedded, modern) =>
            {
                const int fourChannels = 4;
                using var doc = StructureDocuments.Open(string.Empty);
                using var budget = FuzzInputs.Budget();
                var state = new PdfAColourState(new(doc, modern ? PdfALevel.PdfA4 : PdfALevel.PdfA2B, budget.Token));
                var space = new PdfAJpxSpace(family, cmyk ? fourChannels : 1, embedded ? [1] : null);
                PdfAJpxSpaceChecks.Visit(state, space, default);
                PdfAJpxSpaceChecks.Visit(state, space, default);
                var expected = embedded && family == KnownName.ICCBased ? 1 + (cmyk ? 0 : 1) : 0;
                return (state.Context.FailureOf(PdfARule.IccInputProfile)?.Count ?? 0) == expected;
            },
            iter: FuzzInputs.CombinedCases);
}
