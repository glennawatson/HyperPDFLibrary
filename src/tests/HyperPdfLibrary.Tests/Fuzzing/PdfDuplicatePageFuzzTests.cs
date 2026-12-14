// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Copies pages within a document when the pages and annotations are written inline or listed twice.</summary>
public sealed class PdfDuplicatePageFuzzTests
{
    /// <summary>The number of generated copies.</summary>
    private const int Samples = 2000;

    /// <summary>The most pages copied at once.</summary>
    private const int MostCopies = 4;

    /// <summary>A page written inside the page tree.</summary>
    private const string InlinePage = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Annots [<< /Subtype /Link /Dest [3 0 R /Fit] >>] >>";

    /// <summary>The annotations of the first page.</summary>
    private const string Annotations = "[<< /Subtype /Link /Dest [3 0 R /Fit] >> << /Subtype /Square /Rect [1 1 2 2] >> 4 0 R 5 0 R 7]";

    /// <summary>Every copy is a page of the document.</summary>
    [Test]
    public void CopiesAreAdded() =>
        Gen.Select(Gen.Int[0, 1].Array[1, MostCopies], Gen.Int[0, 1 + 1]).Sample(
            static (pages, index) =>
            {
                using var document = PdfDocumentReader.Open(
                    MiniPdf.Build(
                        "<< /Type /Catalog /Pages 2 0 R >>",
                        $"<< /Type /Pages /Kids [3 0 R {InlinePage}] /Count 2 >>",
                        $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Annots {Annotations} >>",
                        "<< /Subtype /Link /Dest [3 0 R /Fit] >>",
                        "<< /Subtype /Square /Rect [1 1 2 2] >>"),
                    null);
                PdfDocumentPageOperations.InsertPages(document, index, document, pages);
                return document.PageCount == pages.Length + 1 + 1;
            },
            iter: Samples);
}
