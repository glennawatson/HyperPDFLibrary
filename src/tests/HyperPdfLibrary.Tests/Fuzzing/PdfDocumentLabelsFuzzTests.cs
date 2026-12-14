// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks cached and uncached labels, copied styles and number-tree keys.</summary>
public sealed class PdfDocumentLabelsFuzzTests
{
    /// <summary>Two pages on opposite sides of the first explicit label range.</summary>
    private const int Pages = 2;

    /// <summary>A fractional key between the two page indices.</summary>
    private const double FractionalIndex = 0.5;

    /// <summary>More slots than the scratch pool retains for either list.</summary>
    private const int LargeList = 4097;

    /// <summary>The first valid range applies to its own page but not to earlier pages.</summary>
    [Test]
    public void InvalidKeysNeverStealTheDecimalFallback() =>
        Gen.Byte.Sample(static number =>
        {
            using var doc = FormDesignDocuments.OpenPlain(Pages);
            var pages = PdfDocumentPages.GetPageSet(doc).Pages;
            if (PdfDocumentLabels.CollectSourceLabels(doc, pages) is not null || PdfDocumentLabels.ReadPageLabel(doc, 0) is not null)
            {
                return false;
            }

            var store = doc.Objects;
            var label = new PdfDictionary(store);
            label.Set(KnownName.S, PdfValue.FromName(KnownName.D));
            label.Set(KnownName.St, PdfValue.FromInteger(number + 1));
            var values = new PdfArray(store);
            foreach (var key in new[] { PdfValue.FromReal(FractionalIndex), PdfValue.Null, PdfValue.FromInteger(-1), PdfValue.FromInteger(long.MaxValue), PdfValue.FromReal(1) })
            {
                values.Add(key);
                values.Add(PdfValue.FromDictionary(label));
            }

            values.Add(PdfValue.FromInteger(0));
            values.Add(PdfValue.Null);
            var tree = new PdfDictionary(store);
            tree.Set(KnownName.Nums, PdfValue.FromArray(values));
            doc.Catalog.Set(KnownName.PageLabels, PdfValue.FromDictionary(tree));
            var source = PdfDocumentLabels.CollectSourceLabels(doc, pages)!;
            var text = (number + 1).ToString(CultureInfo.InvariantCulture);
            if (PdfDocumentLabels.GetLabelRanges(doc).Length != 1 || PdfDocumentLabels.GetPageLabel(doc, 0) != "1" || PdfDocumentLabels.GetPageLabel(doc, 1) != text
                || source[0].Number != 1 || !source[0].Style!.IsName(KnownName.S, KnownName.D) || !ReferenceEquals(source[1].Style, label) || source[1].Number != number + 1)
            {
                return false;
            }

            // This is the cache a reader sees when a concurrent deletion takes place after the page-count check.
            doc.State.PageLabels = [];
            return PdfDocumentLabels.GetPageLabel(doc, 1) is null;
        });

    /// <summary>Oversized scratch buffers are cleared but not retained on the document.</summary>
    [Test]
    public void ReturningLabelBuffersIsBounded() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (largeEntries, largeRanges) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var entries = new List<NameTreeEntry>(largeEntries ? LargeList : 1) { default };
            var ranges = new List<PageLabelRange>(largeRanges ? LargeList : 1) { default };
            PdfDocumentLabels.ReturnLists(doc, entries, ranges);
            var keep = !largeEntries && !largeRanges;
            return entries.Count == 0 && ranges.Count == 0
                && ReferenceEquals(doc.Objects.ScratchPools.Slots<List<NameTreeEntry>>().Take(), entries) == keep
                && ReferenceEquals(doc.Objects.ScratchPools.Slots<List<PageLabelRange>>().Take(), ranges) == keep;
        });
}
