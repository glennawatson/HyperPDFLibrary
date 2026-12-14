// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Forms;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that editing the tab order permutes just the widget slots and can be undone.</summary>
public sealed class PdfFormTabOrderEditingFuzzTests
{
    /// <summary>The number of generated permutations.</summary>
    private const int Samples = 32;

    /// <summary>A rotation preserves the other annotations and changes the order a reopened document uses.</summary>
    [Test]
    public void PermutationsPreserveOtherAnnotations() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Byte,
            Gen.Const(shape.Pick("/Tabs /C", "/Tabs /R", string.Empty)))).Sample(
            static (modern, shift, tabs) =>
            {
                using var doc = PdfDocumentReader.Open(FormRuntimeSamples.Create(tabs), null);
                using var budget = FuzzInputs.Budget();
                if (modern)
                {
                    _ = PdfDocumentVersioning.RaiseVersion(doc, PdfVersion.Pdf20);
                }

                var annots = PdfDocumentPages.GetPage(doc, 0).Dictionary.GetArray(KnownName.Annots)!;
                annots.Add(PdfValue.Null);
                var indices = Enumerable.Range(0, FormRuntimeSamples.WidgetCount).Select(i => (i + shift) % FormRuntimeSamples.WidgetCount).ToArray();
                var expected = indices.Select(annots.GetRaw).Append(PdfValue.Null).ToArray();
                if (PdfFormTabOrderEditing.Set(doc, 0, indices, budget.Token) is not null)
                {
                    return false;
                }

                var page = PdfDocumentPages.GetPage(doc, 0).Dictionary;
                var actual = page.GetArray(KnownName.Annots)!;
                return page.IsName(KnownName.Tabs, KnownName.A) == modern && expected.SequenceEqual(Enumerable.Range(0, actual.Count).Select(actual.GetRaw))
                    && PdfDocumentEditing.Undo(doc) && PdfDocumentPages.GetPage(doc, 0).Dictionary.GetArray(KnownName.Annots)!.GetRaw(0) == annots.GetRaw(0);
            },
            iter: Samples);

    /// <summary>Bad indexes, missing pages, stale lists and a tag-defined order do not change the page.</summary>
    [Test]
    public void DeclinedOrdersLeaveThePageAlone() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).Sample(
            static (tagged, duplicate, index) =>
            {
                using var plain = FormDesignDocuments.OpenPlain(1);
                using var doc = PdfDocumentReader.Open(FormRuntimeSamples.Create(tagged ? "/Tabs /S" : string.Empty), null);
                using var budget = FuzzInputs.Budget();
                var stale = duplicate ? new int[FormRuntimeSamples.WidgetCount] : [index];
                var original = PdfDocumentPages.GetPage(doc, 0).Dictionary;
                return PdfFormTabOrderEditing.Set(doc, 0, stale, budget.Token) is not null
                    && PdfFormTabOrderEditing.Set(doc, -1, stale, budget.Token) is not null
                    && PdfFormTabOrderEditing.Set(plain, 0, [], budget.Token) is not null
                    && ReferenceEquals(original, PdfDocumentPages.GetPage(doc, 0).Dictionary);
            },
            iter: Samples);
}
