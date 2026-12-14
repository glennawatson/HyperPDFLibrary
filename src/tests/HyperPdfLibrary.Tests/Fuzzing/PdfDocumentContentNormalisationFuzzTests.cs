// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that joining content streams is idempotent and undo restores the original sequence.</summary>
public sealed class PdfDocumentContentNormalisationFuzzTests
{
    /// <summary>Only an array of streams is coalesced; both its drawing commands survive.</summary>
    [Test]
    public void CoalescingPreservesTheDrawingAndCanBeUndone() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (array, size) =>
        {
            using var document = StructureDocuments.OpenPage(
                string.Empty,
                array ? "/Contents [4 0 R 5 0 R]" : "/Contents 4 0 R",
                MiniPdf.Stream(string.Empty, "q"),
                MiniPdf.Stream(string.Empty, "Q"));
            using var budget = FuzzInputs.Budget();
            var first = PdfDocumentContentNormalisation.Normalise(document, PdfContentNormalisation.CoalesceContents, size, budget.Token);
            var second = PdfDocumentContentNormalisation.Normalise(document, PdfContentNormalisation.CoalesceContents, size, budget.Token);
            var page = PdfDocumentPages.GetPage(document, 0).Dictionary;
            var content = page.Stream("Contents")!.DecodeToArray(budget.Token);
            return second == 0 && first == (array ? 1 : 0) && content.Contains((byte)'q') && content.Contains((byte)'Q') == array
                && (!array || (PdfDocumentEditing.Undo(document) && PdfDocumentPages.GetPage(document, 0).Dictionary.Array("Contents") is not null));
        });
}
