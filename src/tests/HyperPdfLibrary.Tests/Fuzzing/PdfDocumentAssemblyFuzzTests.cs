// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Editing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that combined documents keep every occurrence of each requested page.</summary>
public sealed class PdfDocumentAssemblyFuzzTests
{
    /// <summary>Check both source changes and repeated pages within runs.</summary>
    /// <returns>The generated page orders.</returns>
    [Test]
    public Task RepeatedAndInterleavedPagesKeepTheirTextAndWidgets() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).SampleAsync(static async (interleave, repeat, preferences) =>
        {
            using var left = PdfDocumentReader.Open(CarryTestDocuments.CreateBook(), null);
            using var right = PdfDocumentReader.Open(CarryTestDocuments.CreateBook(), null);
            using var budget = FuzzInputs.Budget();
            PdfDocument[] sources = [left, right];
            int[] counts = [left.PageCount, right.PageCount];
            var order = interleave ? PdfDocumentCollation.Interleave(counts, 1) : PdfDocumentCollation.Concatenate(counts);
            if (repeat)
            {
                order = [order[0], .. order];
            }

            var bytes = preferences
                ? await PdfDocumentAssembly.AssembleAsync(sources, order, new() { ViewerPreferencesSource = 1 }, budget.Token)
                : await PdfDocumentAssembly.AssembleAsync(sources, order, budget.Token);
            using var result = PdfDocumentReader.Open(bytes, null);
            await Assert.That(result.PageCount).IsEqualTo(order.Length);
            for (var i = 0; i < order.Length; i++)
            {
                var item = order[i];
                var expected = sources[item.Source];
                await Assert.That(PdfDocumentText.GetTextPage(result, i).Text).IsEqualTo(PdfDocumentText.GetTextPage(expected, item.Page).Text);
                await Assert.That(CarryTestDocuments.WidgetNames(result, i).Length).IsEqualTo(CarryTestDocuments.WidgetNames(expected, item.Page).Length);
            }
        });

    /// <summary>A synchronous copy accepts valid subsets and refuses nonexistent sources, pages and preferences.</summary>
    [Test]
    public void SourcesAreValidatedBeforeCopying() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (defaults, extra) =>
        {
            using var book = PdfDocumentReader.Open(CarryTestDocuments.CreateBook(), null);
            using var budget = FuzzInputs.Budget();
            PdfDocument[] sources = [book];
            var bad = sources.Length + extra;
            _ = Assert.Throws<ArgumentException>(() => PdfDocumentAssembly.Assemble(sources, [], budget.Token));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentAssembly.Assemble(sources, [new(bad, 0)], budget.Token));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentAssembly.Assemble(sources, [new(0, book.PageCount + extra)], budget.Token));
            PdfPageReference[] order = [new(0, 1), new(0, 0), new(0, 1)];
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentAssembly.Assemble(sources, order, new() { ViewerPreferencesSource = bad }, budget.Token));
            var bytes = defaults ? PdfDocumentAssembly.Assemble(sources, order, budget.Token) : PdfDocumentAssembly.Assemble(sources, order, new() { ViewerPreferencesSource = 0 }, budget.Token);
            using var result = PdfDocumentReader.Open(bytes, null);
            return result.PageCount == order.Length && CarryTestDocuments.WidgetNames(result, 0).SequenceEqual(CarryTestDocuments.WidgetNames(book, 1));
        });
}
