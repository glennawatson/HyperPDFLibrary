// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Editing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks flattening against the annotations left on each page and the drawing recorded in page content.</summary>
public sealed class PdfDocumentFlatteningFuzzTests
{
    /// <summary>The number of generated edit sequences per property.</summary>
    private const int Samples = 24;

    /// <summary>The number of distinct annotation kinds on the mixed page.</summary>
    private const int Mixed = 3;

    /// <summary>The quarter turn used when generating page rotations.</summary>
    private const int Quarter = 90;

    /// <summary>The first page for single-page edits.</summary>
    private static readonly int[] First = [0];

    /// <summary>Each selection removes only its own annotation kinds and preserves the others after saving.</summary>
    [Test]
    public void SelectionPreservesUntargetedAnnotations() =>
        Gen.Select(Gen.Int[0, (int)PdfFlattenTargets.WithoutLinks], Gen.Bool).Sample(
            static (target, print) =>
            {
                using var doc = PdfDocumentReader.Open(FlattenTestDocuments.WithMixedAnnotations(), null);
                var options = new PdfFlattenOptions { Targets = (PdfFlattenTargets)target, Mode = print ? PdfFlattenMode.Print : PdfFlattenMode.Display };
                var result = PdfDocumentFlattening.Flatten(doc, [0], options);
                var expected = options.Targets switch
                {
                    PdfFlattenTargets.All => Mixed,
                    PdfFlattenTargets.WithoutLinks => Mixed - 1,
                    _ => 1,
                };
                using var saved = PdfDocumentReader.Open(FlattenTestDocuments.SaveCompact(doc), null);
                return result.TotalDrawn == expected && FlattenTestDocuments.AnnotationCount(saved, 0) == Mixed - expected
                    && saved.Catalog.ContainsKey(KnownName.AcroForm) == (options.Targets == PdfFlattenTargets.MarkupOnly)
                    && PdfDocumentFlattening.GetRefusal(saved) == PdfFlattenRefusal.None;
            },
            iter: Samples);

    /// <summary>Missing widget appearances are generated, and hidden widgets are removed without a drawing.</summary>
    [Test]
    public void GeneratedAndHiddenWidgetsHaveDifferentReports() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(
            static (hidden, remove, redraw) =>
            {
                using var doc = PdfDocumentReader.Open(FlattenTestDocuments.WithFieldKinds(hidden ? FlattenTestDocuments.Hidden : FlattenTestDocuments.Print), null);
                var widgets = PdfDocumentPages.GetPage(doc, 0).Dictionary.GetArray(KnownName.Annots)!;
                var count = widgets.Count;
                var acro = doc.Catalog.GetDictionary(KnownName.AcroForm)!;
                acro.Set(KnownName.NeedAppearances, PdfValue.FromBoolean(redraw));
                if (remove)
                {
                    for (var i = 0; i < count; i++)
                    {
                        _ = widgets.GetDictionary(i)!.Remove(KnownName.AP);
                    }
                }

                using var budget = FuzzInputs.Budget();
                var report = PdfDocumentFlattening.FlattenAll(doc, new() { RedrawFields = redraw }, budget.Token);
                var expectedDrawn = hidden ? 0 : count;
                return report.WidgetsDrawn == expectedDrawn && report.WidgetsRemoved == count - expectedDrawn
                    && (!remove || report.AppearancesDrawn == expectedDrawn) && report.FormRemoved
                    && FlattenTestDocuments.AnnotationCount(doc, 0) == 0;
            },
            iter: Samples);

    /// <summary>A tagged widget binds its drawing to structure; a drawing without an owner becomes an artifact.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task TaggedDrawingsAndArtifactsSurviveFlattening() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(
            static async (pageKey, hidden, all) =>
            {
                using var doc = PdfDocumentReader.Open(FlattenTestDocuments.Tagged(pageKey, hidden ? FlattenTestDocuments.Hidden : FlattenTestDocuments.Print), null);
                using var budget = FuzzInputs.Budget();
                var report = all
                    ? await PdfDocumentFlattening.FlattenAllAsync(doc, PdfFlattenOptions.Default, budget.Token)
                    : await PdfDocumentFlattening.FlattenAsync(doc, First, PdfFlattenOptions.Default, budget.Token);
                await Assert.That(report.Artifacts).IsEqualTo(1);
                await Assert.That(report.TaggedContent).IsEqualTo(hidden ? 0 : 1);
                await Assert.That(report.PagesChanged).IsEqualTo(1);
                await Assert.That(report.FormRemoved).IsTrue();
                await Assert.That(FlattenTestDocuments.AnnotationCount(doc, 0)).IsEqualTo(0);
            },
            iter: Samples);

    /// <summary>Baking rotation preserves the display size and removes the page rotation entry.</summary>
    [Test]
    public void BakedRotationsPreserveDisplaySize() =>
        Gen.Select(Gen.Int[0, Mixed], Gen.Bool).Sample(
            static (turns, bake) =>
            {
                using var doc = PdfDocumentReader.Open(FlattenTestDocuments.Rotated(turns * Quarter), null);
                var before = PdfDocumentPages.GetPage(doc, 0);
                var report = PdfDocumentFlattening.Flatten(doc, [0], new PdfFlattenOptions { BakeRotation = bake });
                var after = PdfDocumentPages.GetPage(doc, 0);
                return report.RotationsBaked == (bake && turns != 0 ? 1 : 0) && after.Rotation == (bake ? 0 : turns * Quarter)
                    && Math.Abs(before.Width - after.Width) < float.Epsilon && Math.Abs(before.Height - after.Height) < float.Epsilon;
            },
            iter: Samples);

    /// <summary>A missing appearance is drawn for a highlight; removing a parent annotation repairs its reply and removes the popup.</summary>
    [Test]
    public void GeneratedHighlightAndPopupCleanupAreReported() =>
        Gen.Bool.Sample(static highlight =>
        {
            var file = highlight ? FlattenTestDocuments.WithHighlightWithoutAppearance() : FlattenTestDocuments.WithPopupAndReply();
            using var doc = PdfDocumentReader.Open(file, null);
            var result = PdfDocumentFlattening.Flatten(doc, [0], PdfFlattenMode.Display);
            return result.AnnotationsDrawn == 1 && result.AppearancesDrawn == (highlight ? 1 : 0) && FlattenTestDocuments.AnnotationCount(doc, 0) == (highlight ? 0 : 1);
        });
}
