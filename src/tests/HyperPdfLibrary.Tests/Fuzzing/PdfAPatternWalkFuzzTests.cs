// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks how nested pattern programs and their shadings are found and revisited.</summary>
public sealed class PdfAPatternWalkFuzzTests
{
    /// <summary>A pattern may be a direct or indirect stream. Its underlying colours do not change the enclosing paint state.</summary>
    [Test]
    public void TilingPatternsKeepTheirOwnPaintState() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (indirect, underlying, uncoloured, stream) =>
        {
            var entry = $"<< /PatternType 1 /PaintType {(uncoloured ? PdfAPatterns.Uncoloured : 1)} /Length 1 >>";
            using var doc = StructureDocuments.Open("/Pattern << /Paint 4 0 R /Missing false >>", stream ? $"{entry}\nstream\nq\nendstream" : entry);
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
            var scope = new PdfAColourResourceScope(doc.Catalog, null);
            var found = PdfAPatternWalk.Find(state, scope, doc.Catalog.Key("Paint"));
            if (found is not { } pattern || PdfAPatternWalk.Find(state, scope, doc.Catalog.Key("Missing")) is not null)
            {
                return false;
            }

            PdfAColourSpace? space = underlying ? new(PdfValue.FromName(KnownName.DeviceGray), default, null, false) : null;
            var paint = default(PdfAColourPaintState) with { FillUnderlying = space, StrokeUnderlying = space, ProcessColour = true };
            var frame = new PdfAContentFrame(scope, paint, paint);
            var selected = indirect ? pattern : pattern with { Id = default };
            PdfAPatternWalk.Visit(state, selected, frame);
            PdfAPatternWalk.Visit(state, selected, frame);
            return state.Visited.Contains(new(pattern.Id, PdfAVisitKind.Pattern, 0)) == indirect && state.FormDepth == 0 && state.Depth == 0;
        });

    /// <summary>Two patterns can paint one indirect shading. A direct shading or a missing object has no object ID to record.</summary>
    [Test]
    public void ShadingVisitsAreKeyedByObjectIdentity() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (indirect, missing) =>
        {
            const string shading = "<< /ColorSpace /DeviceRGB >>";
            var value = missing ? "null" : shading;
            using var doc = StructureDocuments.Open($"/K << /PatternType 2 /Shading {(indirect ? "4 0 R" : value)} >>", value);
            using var budget = FuzzInputs.Budget();
            var state = new PdfAColourState(new(doc, PdfALevel.PdfA2B, budget.Token));
            var pattern = new PdfAColourSpace(doc.Catalog.Get(KnownName.K), default, doc.Catalog, false);
            PdfAPatternWalk.Visit(state, pattern, default);
            PdfAPatternWalk.Visit(state, pattern, default);
            const int shadingNumber = 4;
            return state.Visited.Contains(new(new(shadingNumber, 0), PdfAVisitKind.Shading, 0)) == (indirect && !missing);
        });
}
