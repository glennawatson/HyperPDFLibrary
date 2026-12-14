// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the process colorants actually painted, independent of their order in the page stream.</summary>
public sealed class PdfDocumentColorantsFuzzTests
{
    /// <summary>Only nonzero CMYK components are reported, in process order, by both readers.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task OnlyPaintedComponentsAreListed() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool).SampleAsync(static async (cyan, magenta, yellow, black) =>
        {
            var components = new[] { cyan, magenta, yellow, black };
            var operators = string.Join(' ', components.Select(static on => on ? "1" : "0"));
            using var doc = StructureDocuments.OpenPage(string.Empty, "/Contents 4 0 R", MiniPdf.Stream(string.Empty, $"{operators} k 0 0 10 10 re f"));
            using var budget = FuzzInputs.Budget();
            var all = new[] { "Cyan", "Magenta", "Yellow", "Black" };
            var expected = all.Where((_, index) => components[index]).ToArray();
            var read = await PdfDocumentColorants.GetPageColorantsAsync(doc, 0, budget.Token);
            await Assert.That(read.Select(static c => c.Name).SequenceEqual(expected)).IsTrue();
            await Assert.That(ReadNames(doc).SequenceEqual(expected)).IsTrue();
        });

    /// <summary>Missing pages throw, but an unreadable content stream contributes no ink.</summary>
    [Test]
    public void BrokenStreamsAndMissingPagesAreDifferent() =>
        Gen.Bool.Sample(static invalid =>
        {
            var doc = StructureDocuments.OpenPage(string.Empty, "/Contents 4 0 R", MiniPdf.Stream("/Filter /FlateDecode", "broken"));
            string[] colors;
            using (doc)
            {
                _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentColorants.GetPageColorants(doc, invalid ? -1 : doc.PageCount));
                colors = ReadNames(doc);
            }

            _ = Assert.Throws<ObjectDisposedException>(() => PdfDocumentColorants.GetPageColorants(doc, 0));
            return colors.Length == 0;
        });

    /// <summary>Reads through the synchronous entry point.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The names from the first page.</returns>
    private static string[] ReadNames(PdfDocument document) => Array.ConvertAll(PdfDocumentColorants.GetPageColorants(document, 0), static color => color.Name);
}
