// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Rendering;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks reference counting and invalidation for renderer caches shared by one document.</summary>
public sealed class PdfDocumentRenderingFuzzTests
{
    /// <summary>Only the last matching release drops an entry. Late releases never close its replacement.</summary>
    [Test]
    public void ReleasesApplyToTheAcquiredEntry() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (intent, capacity) =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            var options = PdfRenderOptions.Default with { ImageCacheBytes = capacity };
            var first = Acquire(document, options, intent);
            var second = Acquire(document, options, intent);
            PdfDocumentRendering.ReleaseRendererCache(document, first);
            if (!ReferenceEquals(first, second) || second.Users != 1)
            {
                return false;
            }

            PdfDocumentRendering.ReleaseRendererCache(document, second);
            PdfDocumentRendering.ReleaseRendererCache(document, second);
            var replacement = Acquire(document, options, intent);
            PdfDocumentRendering.ReleaseRendererCache(document, first);
            PdfDocumentRendering.ReleaseRendering(document);
            PdfDocumentRendering.ReleaseRendererCache(document, replacement);
            return !ReferenceEquals(replacement, first) && first.Users == 0 && replacement.Users == 1;
        });

    /// <summary>Refreshing with or without renderer caches picks up the active font generation and drops dead renderer references.</summary>
    [Test]
    public void ChangingFontsRefreshesOnlyTheCurrentGeneration() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (normal, intent) =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            if (intent)
            {
                document.State.IntentRenderCache = new(document);
                _ = Acquire(document, PdfRenderOptions.Default, true);
            }

            if (normal)
            {
                _ = Acquire(document, PdfRenderOptions.Default, false);
            }

            document.State.FontDataGeneration = -1;
            PdfDocumentRendering.RefreshFontData(document);
            PdfDocumentRendering.RefreshChangedFontData(document);
            var generation = document.State.FontDataGeneration;
            document.State.Renderers.Add(new(null!));
            using var renderer = new PdfPageRenderer(document);
            var retained = document.State.Renderers.Count;
            document.State.Renderers.Add(new(null!));
            PdfDocumentRendering.ReleaseRendering(document);
            return generation == document.DrawingServices.FontResourceGeneration && retained == 1 && document.State.Renderers.Count == 0;
        });

    /// <summary>Acquires one use of the requested cache flavour.</summary>
    /// <param name="document">The cache owner.</param>
    /// <param name="options">Settings that must match for reuse.</param>
    /// <param name="intent">Whether output-intent colours apply.</param>
    /// <returns>The acquired entry.</returns>
    private static PdfRenderCacheEntry Acquire(PdfDocument document, PdfRenderOptions options, bool intent) =>
        intent ? PdfDocumentRendering.GetOutputIntentRendererCache(document, options, PdfDocumentRendering.GetRenderCache(document)) : PdfDocumentRendering.GetRendererCache(document, options);
}
