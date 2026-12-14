// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the identity and version used by renderers before and after layer changes.</summary>
public sealed class PdfDocumentLayersFuzzTests
{
    /// <summary>Readers share the winning set. Unrelated edits advance its version; a new set starts above that version.</summary>
    [Test]
    public void RefreshPreservesUnchangedGroupsAndAdvancesReplacements() =>
        Gen.Bool.Sample(static initial =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            PdfDocumentLayers.RefreshOptionalContent(document);
            var original = PdfDocumentLayers.GetOptionalContent(document);
            var version = original.Version;
            PdfDocumentLayers.RefreshOptionalContent(document);
            if (!ReferenceEquals(original, PdfDocumentLayers.GetOrCreate(document)) || original.Version <= version)
            {
                return false;
            }

            _ = PdfDocumentLayerEditing.AddLayer(document, new("Added") { IsVisible = initial });
            var next = PdfDocumentLayers.GetOptionalContent(document);
            return !ReferenceEquals(original, next) && next.Version > original.Version && next.Layers.Single().IsVisible == initial
                && ReferenceEquals(next, PdfDocumentLayers.GetOptionalContent(document));
        });
}
