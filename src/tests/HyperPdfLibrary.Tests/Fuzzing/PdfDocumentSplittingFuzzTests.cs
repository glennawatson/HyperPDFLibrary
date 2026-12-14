// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Tests.Editing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that each planned split contains exactly the source pages assigned to it.</summary>
public sealed class PdfDocumentSplittingFuzzTests
{
    /// <summary>Check split files by their field names, which differ between the two source pages.</summary>
    /// <returns>The generated splits.</returns>
    [Test]
    public Task SplitPartsKeepTheSelectedPages() =>
        Gen.Select(Gen.Bool, Gen.OneOf(1, CarryTestDocuments.BookPages, int.MaxValue)).SampleAsync(static async (outline, size) =>
        {
            using var doc = PdfDocumentReader.Open(CarryTestDocuments.CreateBook(), null);
            using var budget = FuzzInputs.Budget();
            var plan = outline ? PdfDocumentSplitting.PlanByOutline(doc) : PdfDocumentSplitting.PlanByPageCount(doc, size);
            var seen = 0;
            await foreach (var item in PdfDocumentSplitting.SplitAsync(doc, plan, budget.Token))
            {
                using var part = PdfDocumentReader.Open(item.Bytes, null);
                await Assert.That(item.Part.FirstPage).IsEqualTo(seen);
                await Assert.That(item.Part.Title is not null).IsEqualTo(outline);
                await Assert.That(part.PageCount).IsEqualTo(item.Part.PageCount);
                for (var index = 0; index < part.PageCount; index++)
                {
                    await Assert.That(CarryTestDocuments.WidgetNames(part, index)).IsEquivalentTo(CarryTestDocuments.WidgetNames(doc, seen));
                    seen++;
                }
            }

            await Assert.That(seen).IsEqualTo(doc.PageCount);
        });

    /// <summary>Checking a part cannot overflow its end page. The synchronous iterator yields the same page groups as the plan.</summary>
    [Test]
    public void HugeRangesAreRejectedBeforeEnumeration() =>
        Gen.Bool.Sample(static last =>
        {
            using var doc = PdfDocumentReader.Open(CarryTestDocuments.CreateBook(), null);
            using var budget = FuzzInputs.Budget();
            PdfSplitPart[] bad = [new(null, last ? 1 : int.MaxValue, last ? int.MaxValue : 1)];
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentSplitting.Split(doc, bad, budget.Token));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentSplitting.SplitAsync(doc, bad, budget.Token));
            var plan = PdfDocumentSplitting.PlanByPageCount(doc, last ? int.MaxValue : 1);
            var count = 0;
            foreach (var output in PdfDocumentSplitting.Split(doc, plan, budget.Token))
            {
                using var part = PdfDocumentReader.Open(output.Bytes, null);
                if (part.PageCount != output.Part.PageCount || output.Part.FirstPage != count)
                {
                    return false;
                }

                count += part.PageCount;
            }

            return count == doc.PageCount;
        });
}
