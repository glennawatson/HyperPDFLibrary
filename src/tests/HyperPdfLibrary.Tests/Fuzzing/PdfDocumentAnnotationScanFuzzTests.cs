// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the scan for media and 3D annotations, both when the page is in memory and when it has to be read first.</summary>
public sealed class PdfDocumentAnnotationScanFuzzTests
{
    /// <summary>Every subtype that needs a player or a viewer, and some that do not.</summary>
    private static readonly string[] Subtypes = ["Sound", "Movie", "Screen", "RichMedia", "3D", "Text", "Link", "Unknown", "FileAttachment"];

    /// <summary>Each subtype is classified the same whether the annotations are read before or after a wait.</summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>The property run.</returns>
    [Test]
    public Task SubtypesAreClassifiedAfterTheLoad(CancellationToken cancellationToken) =>
        Gen.Int[0, Subtypes.Length - 1].SampleAsync(
            async index =>
            {
                var bytes = MiniPdf.Build(
                    "<< /Type /Catalog /Pages 2 0 R >>",
                    "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots 4 0 R >>",
                    "[5 0 R]",
                    $"<< /Type /Annot /Subtype /{Subtypes[index]} /Rect [0 0 1 1] >>");
                var expected = PdfAnnotationContent.None;
                if (Subtypes[index] is "Sound" or "Movie" or "Screen" or "RichMedia")
                {
                    expected = PdfAnnotationContent.Multimedia;
                }
                else if (Subtypes[index] == "3D")
                {
                    expected = PdfAnnotationContent.ThreeD;
                }

                using var source = new PdfPrefetcherFuzzTests.DeferredSource(bytes);
                using var document = PdfDocumentReader.OpenWith(source, false, PdfOpenOptions.Default);
                _ = PdfDocumentPages.GetPage(document, 0);
                source.Pause();
                var pending = PdfDocumentContent.ScanAnnotationsAsync(document, 0, cancellationToken);
                var waited = !pending.IsCompleted;
                source.Resume();
                var after = await pending;
                var ready = await PdfDocumentContent.ScanAnnotationsAsync(document, 0, cancellationToken);
                var beyond = await PdfDocumentContent.ScanAnnotationsAsync(document, 1, cancellationToken);
                return waited && after == expected && ready == expected && beyond == PdfAnnotationContent.None;
            },
            iter: 40,
            threads: 1);
}
