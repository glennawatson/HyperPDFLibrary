// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks transfer functions in a top-level halftone and its individual colourants.</summary>
public sealed class PdfAConversionHalftonesFuzzTests
{
    /// <summary>A direct halftone at the nesting limit is visited, but its children fall outside the walk.</summary>
    [Test]
    public void CollectionStopsBeyondTheNestingLimit() =>
        Gen.Bool.Sample(static nested =>
        {
            using var doc = StructureDocuments.Open("/HalftoneType 1");
            var value = PdfValue.FromDictionary(doc.Catalog);
            var root = nested ? PdfValue.FromArray(new(doc.Objects, [value])) : value;
            List<PdfDictionary> found = [];
            PdfAConversionHalftones.Collect(doc.Objects, root, found, PdfLimits.MaxNesting);
            return nested ? found.Count == 0 : found.Count == 1 && ReferenceEquals(found[0], doc.Catalog);
        });

    /// <summary>The default colourant may have either transfer setting. Spot colourants require one and process colourants must not have one.</summary>
    [Test]
    public void RefusalDistinguishesNestedAndStandaloneHalftones() =>
        Gen.Select(Gen.OneOf("Default", "Black", "Orange"), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (name, transfer, standalone, indirect) =>
        {
            var single = $"<< /HalftoneType 1 {(transfer ? "/TransferFunction /Identity" : string.Empty)} >>";
            var group = $"<< /HalftoneType 5 /{name} {(indirect ? "4 0 R" : single)} /Other false >>";
            using var doc = StructureDocuments.Open($"/K [{(standalone ? single : group)}]", indirect && !standalone ? single : "null");
            using var budget = FuzzInputs.Budget();
            var session = new PdfAConversionSession(doc, PdfALevel.PdfA2B, [], budget.Token);
            PdfAConversionHalftones.Check(session);
            return session.HasProblems == (standalone ? transfer : name != "Default" && transfer != (name == "Orange"));
        });
}
