// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.TestAssets;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks calculation and tab order against the field names, rectangles and tag tree in the file.</summary>
public sealed class PdfFormOrderFuzzTests
{
    /// <summary>The most fields used to exercise both the short and long calculation orders.</summary>
    private const int Fields = 64;

    /// <summary>The number of generated orders.</summary>
    private const int Samples = 32;

    /// <summary>Only the first occurrence of each named field is appended, even for a partly malformed order.</summary>
    /// <returns>The asynchronous order checks.</returns>
    [Test]
    public Task CalculationOrderKeepsFirstOccurrence() =>
        Gen.Select(Gen.Int[1, Fields], Gen.Byte).SampleAsync(
            static async (fields, repeat) =>
            {
                var distinct = 1 + (repeat % fields);
                using var doc = PdfDocumentReader.Open(FormCalculationOrderTests.Build(fields, distinct), null);
                var form = PdfDocumentForms.GetForm(doc);
                using var budget = FuzzInputs.Budget();
                var order = doc.Catalog.GetDictionary(KnownName.AcroForm)!.GetArray(KnownName.CO)!;
                order.Add(PdfValue.Null);
                order.Add(PdfValue.FromDictionary(new(doc.Objects)));
                var expected = Enumerable.Range(0, distinct).Select(static i => string.Create(CultureInfo.InvariantCulture, $"Field{i}")).ToArray();
                List<string> output = [expected[0]];
                PdfFormOrder.GetCalculationOrder(form, output);
                await Assert.That(output.Skip(1).SequenceEqual(expected)).IsTrue();
                await Assert.That((await PdfFormAsync.GetCalculationOrderAsync(form, budget.Token)).SequenceEqual(expected)).IsTrue();
            },
            iter: Samples);

    /// <summary>Rows, columns and annotation order agree with the positions after page rotation.</summary>
    /// <returns>The asynchronous sequence checks.</returns>
    [Test]
    public Task TabSequenceIsStableForTiedPositions() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Pick("C", "R", "A", "S")),
            Gen.Const(shape.Pick("0", "90", "180", "270")),
            Gen.Const(shape.Flag()))).SampleAsync(
            static async (tabs, rotation, tied) =>
            {
                using var doc = PdfDocumentReader.Open(FormRuntimeSamples.Create($"/Tabs /{tabs} /Rotate {rotation}"), null);
                using var budget = FuzzInputs.Budget();
                var page = PdfDocumentPages.GetPage(doc, 0);
                var annots = page.Dictionary.GetArray(KnownName.Annots)!;
                if (tied)
                {
                    annots.GetDictionary(1)!.Set(KnownName.Rect, annots.GetDictionary(0)!.GetRaw(KnownName.Rect));
                }

                annots.Add(PdfValue.Null);
                var form = PdfDocumentForms.GetForm(doc);
                var widgets = FormDesignDocuments.Widgets(doc, 0);
                var expected = tabs switch
                {
                    "R" => widgets.OrderBy(w => page.ToViewerRectangle(w.Bounds).Bottom).ThenBy(w => page.ToViewerRectangle(w.Bounds).Left),
                    "C" => widgets.OrderBy(w => page.ToViewerRectangle(w.Bounds).Left).ThenBy(w => page.ToViewerRectangle(w.Bounds).Bottom),
                    _ => widgets.OrderBy(static w => w.Index),
                };
                var actual = await PdfFormAsync.GetTabSequenceAsync(form, 0, budget.Token);
                await Assert.That(actual.SequenceEqual(expected.Select(static w => w.Index))).IsTrue();
                await Assert.That(await PdfFormAsync.GetTabSequenceAsync(form, -1, budget.Token)).IsEmpty();
                await Assert.That(PdfFormOrder.GetTabOrder(form, -1)).IsEqualTo(PdfTabOrder.Unspecified);
            },
            iter: Samples);

    /// <summary>The tab key visits tagged widgets in structure order, followed by the remaining annotation slots.</summary>
    [Test]
    public void TaggedWidgetsPrecedeUnlistedWidgets() =>
        Gen.Bool.Sample(static reverse =>
        {
            var tree = $"/StructTreeRoot << /Type /StructTreeRoot /K [<< /Type /StructElem /S /Form /Pg 3 0 R /K << /Type /OBJR /Obj {(reverse ? "7 0 R" : "6 0 R")} >> >>] >>";
            using var doc = PdfDocumentReader.Open(FormRuntimeSamples.Create("/Tabs /S", tree), null);
            var page = PdfDocumentPages.GetPage(doc, 0);
            var annots = page.Dictionary.GetArray(KnownName.Annots)!;
            var direct = annots.GetDictionary(0)!.Clone();
            _ = direct.Remove(KnownName.Rect);
            annots.Add(PdfValue.FromDictionary(direct));
            var expected = reverse ? FormRuntimeSamples.QtyIndex : FormRuntimeSamples.PriceIndex;
            var order = new List<int>();
            PdfFormOrder.GetTabSequence(PdfDocumentForms.GetForm(doc), 0, order);
            return order.Count == annots.Count && order[0] == expected && order.Skip(1).SequenceEqual(Enumerable.Range(0, annots.Count).Where(i => i != expected));
        });

    /// <summary>Only valid object references reached within the tag depth limit receive an ordinal.</summary>
    [Test]
    public void StructureOrderRecordsEachValidObjectOnce() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(
            static (number, deep) =>
            {
                using var budget = FuzzInputs.Budget();
                var root = new PdfStructureElement(new(null), default, null);
                var child = new PdfStructureElement(new(null), default, root);
                var valid = new PdfStructureKid(PdfStructureKidKind.Object, null, 0, -1, new(number + 1, 0), default);
                root.AddKid(valid);
                root.AddKid(valid with { Object = default });
                root.AddKid(new(PdfStructureKidKind.Element, null, 0, -1, default, default));
                root.AddKid(new(PdfStructureKidKind.Element, child, 0, -1, default, default));
                child.AddKid(valid);
                child.AddKid(valid with { Object = new(number + Fields + 1, 0) });
                var ordinals = new Dictionary<int, int>();
                PdfFormOrder.Number(root, ordinals, deep ? PdfLimits.MaxNesting : 0, budget.Token);
                return ordinals[number + 1] == 0 && ordinals.Count == (deep ? 1 : 1 + 1);
            },
            iter: Samples);
}
