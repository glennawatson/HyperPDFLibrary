// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Features;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that opening settings, document actions and print preferences survive independent edits.</summary>
public sealed class PdfDocumentCatalogEditingFuzzTests
{
    /// <summary>The highest permitted print copy count.</summary>
    private const int MaxCopies = 5;

    /// <summary>Setting the default layout or mode removes its key without disturbing the other setting.</summary>
    /// <returns>The generated catalog checks.</returns>
    [Test]
    public Task OpeningSettingsPreserveIndependentValues() =>
        Gen.Select(Gen.Enum<PdfPageLayout>(), Gen.Enum<PdfPageMode>(), Gen.Bool, Gen.Byte).SampleAsync(static async (layout, mode, clear, seed) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            await PdfDocumentCatalogEditing.SetPageLayoutAsync(doc, layout, budget.Token);
            await PdfDocumentCatalogEditing.SetPageModeAsync(doc, mode, budget.Token);
            var target = PdfBookmarkTarget.ToNamedDestination(seed.ToString(CultureInfo.InvariantCulture));
            await PdfDocumentCatalogEditing.SetOpenActionAsync(doc, target, budget.Token);
            await Assert.That(doc.Catalog.GetDictionary(KnownName.OpenAction)!.GetName(KnownName.S)).IsEqualTo((PdfName)KnownName.GoTo);
            PdfDocumentCatalogEditing.SetOpenAction(doc, PdfBookmarkTarget.ToPage(PdfExplicitDestination.FitPage(0)));
            await Assert.That(doc.Catalog.GetArray(KnownName.OpenAction)).IsNotNull();
            PdfDocumentCatalogEditing.SetOpenAction(doc, PdfBookmarkTarget.ToUri("https://example.test/"));
            await Assert.That(doc.Catalog.GetDictionary(KnownName.OpenAction)!.IsName(KnownName.S, KnownName.URI)).IsTrue();
            PdfDocumentCatalogEditing.SetOpenAction(doc, clear ? PdfBookmarkTarget.Nowhere : null);
            var read = PdfDocumentViewerPreferences.GetViewerPreferences(doc);
            await Assert.That(read.PageLayout).IsEqualTo(layout.ToString());
            await Assert.That(read.PageMode).IsEqualTo(mode.ToString());
            await Assert.That(doc.Catalog.ContainsKey(KnownName.OpenAction)).IsFalse();
        });

    /// <summary>Each additional action can be removed without touching its siblings or retaining an empty actions dictionary.</summary>
    /// <returns>The script round trips.</returns>
    [Test]
    public Task DocumentEventsRemainIndependent() =>
        Gen.Byte.SampleAsync(static async seed =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            var events = Enum.GetValues<PdfDocumentActionEvent>();
            foreach (var kind in events)
            {
                PdfDocumentCatalogEditing.SetDocumentAction(doc, kind, null);
                await PdfDocumentCatalogEditing.SetDocumentActionAsync(doc, kind, string.Create(CultureInfo.InvariantCulture, $"var x = {seed};"), budget.Token);
            }

            await Assert.That(PdfDocumentActions.GetTriggers(doc).Length).IsEqualTo(events.Length);
            foreach (var kind in events)
            {
                PdfDocumentCatalogEditing.SetDocumentAction(doc, kind, string.Empty);
            }

            await Assert.That(doc.Catalog.ContainsKey(KnownName.AA)).IsFalse();
        });

    /// <summary>Print-only edits preserve display settings and reject malformed ranges before changing the catalog.</summary>
    /// <returns>The generated preference checks.</returns>
    [Test]
    public Task PrintAndDisplayPreferencesDoNotReplaceEachOther() =>
        Gen.Select(Gen.Bool, Gen.Int[1, MaxCopies]).SampleAsync(static async (value, copies) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            using var budget = FuzzInputs.Budget();
            PdfDocumentCatalogEditing.SetViewerPreferences(doc, new() { Duplex = string.Empty });
            await Assert.That(doc.Catalog.ContainsKey(KnownName.ViewerPreferences)).IsFalse();
            var change = new PdfViewerPreferencesEdit
            {
                HideToolbar = value, HideMenubar = !value, HideWindowUI = value, CenterWindow = !value, FitWindow = value,
                DisplayDocTitle = value, NonFullScreenPageMode = "UseOutlines", Direction = value ? "R2L" : "L2R",
            };
            await PdfDocumentCatalogEditing.SetViewerPreferencesAsync(doc, change, budget.Token);
            PdfViewerPreferencesEdit[] print =
            [
                new() { ViewArea = "MediaBox" }, new() { ViewClip = "CropBox" }, new() { PrintArea = "TrimBox" }, new() { PrintClip = "ArtBox" },
                new() { PrintScaling = "None" }, new() { Duplex = "Simplex" }, new() { PickTrayByPdfSize = !value }, new() { NumCopies = copies }, new() { PrintPageRange = [1, 1] },
            ];
            foreach (var setting in print)
            {
                PdfDocumentCatalogEditing.SetViewerPreferences(doc, setting);
            }

            var read = PdfDocumentViewerPreferences.GetViewerPreferences(doc);
            await Assert.That(read.HideToolbar).IsEqualTo(value);
            await Assert.That(read.Direction).IsEqualTo(change.Direction);
            await Assert.That(read.NumCopies).IsEqualTo(copies);
            await Assert.That(read.PrintPageRange.SequenceEqual([1, 1])).IsTrue();
            PdfDocumentCatalogEditing.SetViewerPreferences(doc, new() { Duplex = string.Empty, PrintPageRange = [] });
            await Assert.That(PdfDocumentViewerPreferences.GetViewerPreferences(doc).Duplex).IsNull();
            foreach (var ranges in new int[][] { [1], [0, 1], [MaxCopies, 1] })
            {
                await Assert.That(() => PdfDocumentCatalogEditing.SetViewerPreferences(doc, new() { PrintPageRange = ranges })).Throws<ArgumentException>();
            }

            await Assert.That(() => PdfDocumentCatalogEditing.SetViewerPreferences(doc, new() { Direction = "up" })).Throws<ArgumentException>();
            await Assert.That(() => PdfDocumentCatalogEditing.SetViewerPreferences(doc, new() { NumCopies = value ? 0 : MaxCopies + 1 })).Throws<ArgumentException>();
        });
}
