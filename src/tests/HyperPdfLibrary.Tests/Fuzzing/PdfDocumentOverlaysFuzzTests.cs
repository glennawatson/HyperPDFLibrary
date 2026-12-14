// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Editing;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks page mapping and stacking when pages are drawn on another document.</summary>
public sealed class PdfDocumentOverlaysFuzzTests
{
    /// <summary>The largest generated page set.</summary>
    private const int MaxPages = 5;

    /// <summary>Repeated mappings draw twice but share their imported form; undo restores the original page.</summary>
    /// <returns>The generated edits.</returns>
    [Test]
    public Task MappingsPreserveOrderAndShareSourceForms() =>
        Gen.Select(Gen.Int[1, MaxPages], Gen.Bool, Gen.OneOf(Enum.GetValues<PdfOverlayFit>()), Gen.Bool).SampleAsync(static async (count, behind, fit, layer) =>
        {
            using var budget = FuzzInputs.Budget();
            using var source = PdfDocumentReader.Open(EditingTestDocuments.CreateStructured(), null);
            using var target = PdfDocumentReader.Open(EditingTestDocuments.CreateFlat(count), null);
            var mappings = PdfDocumentOverlays.MapCycling(count, source.PageCount);
            for (var i = 0; i < mappings.Length; i++)
            {
                await Assert.That(mappings[i]).IsEqualTo(new(i, i % source.PageCount));
            }

            var options = PdfOverlayOptions.Default with
            {
                Placement = behind ? PdfOverlayPlacement.Underlay : PdfOverlayPlacement.Overlay,
                Fit = fit,
                Annotations = PdfAnnotationFilter.None,
                LayerName = layer ? "Template" : null,
            };
            var repeated = PdfDocumentOverlays.MapEveryPage(count, mappings[^1].SourcePage);
            PdfDocumentOverlays.OverlayPages(target, source, repeated, options);
            await Assert.That(ReferenceEquals(OverlayTests.FormOf(target, 0), OverlayTests.FormOf(target, count - 1))).IsTrue();
            await Assert.That(PdfDocumentEditing.Undo(target)).IsTrue();
            await PdfDocumentOverlays.OverlayPagesAsync(target, source, (PdfOverlayMapping[])[.. mappings, mappings[0]], options, budget.Token);
            var streams = OverlayTests.Streams(target, 0);
            await Assert.That(streams.Count(static s => s.Contains(" Do", StringComparison.Ordinal))).IsEqualTo(1 + 1);
            await Assert.That(streams[behind ? 0 : streams.Length - 1]).Contains(" Do");
            await Assert.That(OverlayTests.FormOf(target, 0).Dictionary.ContainsKey(KnownName.OC)).IsEqualTo(layer);
        });
}
