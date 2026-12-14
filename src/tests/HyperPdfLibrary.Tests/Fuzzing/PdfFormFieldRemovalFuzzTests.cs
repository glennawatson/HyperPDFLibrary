// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks batch removal against the remaining field hierarchy, calculation order and annotation lists.</summary>
public sealed class PdfFormFieldRemovalFuzzTests
{
    /// <summary>The fields in the group being removed.</summary>
    private const int GroupSize = 2;

    /// <summary>The generated number of form trees.</summary>
    private const int Samples = 24;

    /// <summary>Selecting a group and one of its descendants removes each widget once and preserves unrelated fields.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task GroupRemovalDoesNotCountChildrenTwice() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(
            static async (tagged, groupFirst, asynchronous) =>
            {
                using var doc = tagged ? FormDesignDocuments.OpenTagged() : FormDesignDocuments.OpenPlain(1);
                using var budget = FuzzInputs.Budget();
                const string first = "group.first";
                const string sibling = "group.other";
                const string survivor = "survivor";
                const string group = "group";
                var action = new PdfFieldActions { Calculate = "event.value=1" };
                _ = PdfFormFieldCreation.CreateFields(doc, [
                    FormDesignDocuments.Text(survivor, 0) with { Actions = action },
                    FormDesignDocuments.Text(first, 1) with { Actions = action },
                    FormDesignDocuments.Text(sibling, GroupSize),
                ]);
                string[] names = [groupFirst ? group : first, groupFirst ? first : group, group, "missing"];
                var result = asynchronous ? await PdfFormFieldRemoval.RemoveFieldsAsync(doc, names, budget.Token) : PdfFormFieldRemoval.RemoveFields(doc, names);
                await Assert.That(result.WidgetCount).IsEqualTo(GroupSize);
                await Assert.That(result.Removed).IsEquivalentTo([group]);
                await Assert.That(result.Skipped.Single()).Contains("missing");
                await Assert.That(result.Unresolved).IsEmpty();
                using var saved = PdfDocumentReader.Open(FormDesignDocuments.SaveCompact(doc), null);
                await Assert.That(PdfFormFieldEditing.GetFields(saved).Single().Name).IsEqualTo(survivor);
                await Assert.That(FormDesignDocuments.FindDanglingReferences(saved)).IsEmpty();
                await Assert.That(PdfDocumentEditing.Undo(doc)).IsTrue();
                await Assert.That(PdfFormFieldEditing.GetField(doc, first)).IsNotNull();
            },
            iter: Samples);

    /// <summary>Removing from inline or indirect annotation arrays leaves direct links and unrelated calculation order entries alone.</summary>
    [Test]
    public void RemovesOnlySelectedReferences() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (indirect, calculate, inline) =>
        {
            const string field = "<< /T (x) /Subtype /Widget /FT /Tx /Rect [0 0 2 2] >>";
            const string annots = "[null << /Subtype /Link >> 4 0 R]";
            using var doc = StructureDocuments.OpenPage(
                $"/AcroForm << /Fields [{(inline ? field : "4 0 R")}] /CO {(calculate ? "[0 4 0 R 1]" : "[0 1]")} >>",
                $"/Annots {(indirect ? "5 0 R" : annots)}",
                field,
                annots);
            using var budget = FuzzInputs.Budget();
            var removal = PdfFormFieldRemoval.RemoveFields(doc, ["x", "x"], budget.Token);
            if (inline)
            {
                return removal.Removed.Length == 0 && removal.Skipped.Length == GroupSize;
            }

            var kept = doc.Catalog.GetDictionary(KnownName.AcroForm)!.GetArray(KnownName.CO)!;
            return removal.WidgetCount == 1 && kept.Count == GroupSize && kept.GetInt32(0) == 0 && kept.GetInt32(1) == 1
                && PdfFormFieldEditing.GetFields(doc).Length == 0 && PdfFormFieldRemoval.RemoveField(doc, "x", budget.Token).Skipped.Length == 1;
        });
}
