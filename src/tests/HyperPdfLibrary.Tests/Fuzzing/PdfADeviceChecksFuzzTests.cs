// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how the page output intent and blending space establish a CMYK device colour.</summary>
public sealed class PdfADeviceChecksFuzzTests
{
    /// <summary>A CMYK intent or blend is sufficient. A page intent takes priority over a document intent.</summary>
    [Test]
    public void CmykCanComeFromEitherSource() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (page, blend) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA4, budget.Token))
            {
                DocumentOutputSpace = PdfAIccProfiles.CmykText,
                PageOutputSpace = page ? PdfAIccProfiles.RgbText : null,
                TransparencySpace = blend ? PdfAIccProfiles.CmykText : null,
            };
            PdfADeviceChecks.Check(state, KnownName.DeviceCMYK);
            return (state.Context.FailureOf(PdfARule.DeviceCmykPdfA4) is not null) == (page && !blend);
        });
}
