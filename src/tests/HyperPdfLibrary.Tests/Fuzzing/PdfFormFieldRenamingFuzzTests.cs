// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks subtree moves, tooltip inheritance and refusals for names that would corrupt a form's field tree.</summary>
public sealed class PdfFormFieldRenamingFuzzTests
{
    /// <summary>The generated hierarchy count per property.</summary>
    private const int Samples = 24;

    /// <summary>The terminal fields in the refusal fixture.</summary>
    private const int FieldCount = 2;

    /// <summary>Renaming a group carries all descendants. Only tooltips that were their old names follow the change.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task GroupMovesCarryDescendantsAndTooltips() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Byte, Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).SampleAsync(
            static async (seed, partial, custom) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                using var budget = FuzzInputs.Budget();
                const string group = "parent.group";
                const string oldName = "parent.group.child";
                var leaf = string.Create(CultureInfo.InvariantCulture, $"branch{seed}");
                var full = partial ? $"parent.{leaf}" : leaf;
                var field = FormDesignDocuments.Text(oldName, 0) with { Value = "kept", Tooltip = custom ? "title" : null };
                _ = PdfFormFieldCreation.CreateField(doc, field);
                var move = partial ? await PdfFormFieldRenaming.RenameFieldPartialAsync(doc, group, leaf, budget.Token) : await PdfFormFieldRenaming.RenameFieldAsync(doc, group, leaf, budget.Token);
                await Assert.That(move.Renamed).IsTrue();
                await Assert.That(move.OldName).IsEqualTo(group);
                await Assert.That(move.NewName).IsEqualTo(full);
                await Assert.That(move.Reason).IsNull();
                await Assert.That(move.Unresolved).IsEmpty();
                using var saved = PdfDocumentReader.Open(FormDesignDocuments.SaveCompact(doc), null);
                var details = PdfFormFieldEditing.GetField(saved, $"{full}.child")!;
                await Assert.That(details.Tooltip).IsEqualTo(custom ? "title" : details.Name);
                await Assert.That(details.Value).IsEqualTo("kept");
                await Assert.That(PdfFormFieldEditing.GetField(saved, oldName)).IsNull();
            },
            iter: Samples);

    /// <summary>A rejected rename does not change a field or create undo history.</summary>
    [Test]
    public void InvalidMovesPreserveTheWholeTree() =>
        Gen.Bool.Sample(static cancelPartial =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            using var budget = FuzzInputs.Budget();
            _ = PdfFormFieldCreation.CreateFields(doc, [FormDesignDocuments.Text("a", 0), FormDesignDocuments.Text("b.c", 1)]);
            var history = PdfDocumentEditing.GetHistory(doc).UndoCount;
            PdfFieldRename[] refused =
            [
                PdfFormFieldRenaming.RenameFieldPartial(doc, "b.c", cancelPartial ? "c" : "q.q"),
                PdfFormFieldRenaming.RenameFieldPartial(doc, "a", string.Empty, budget.Token),
                PdfFormFieldRenaming.RenameField(doc, "a", "b.c", budget.Token),
                PdfFormFieldRenaming.RenameField(doc, "b", "b.c.d"),
                PdfFormFieldRenaming.RenameField(doc, "b", "a.d"),
                PdfFormFieldRenaming.RenameField(doc, "absent", "fresh"),
                PdfFormFieldRenaming.RenameField(doc, "a", ".empty"),
            ];
            return Array.TrueForAll(refused, static result => !result.Renamed && !string.IsNullOrEmpty(result.Reason))
                && PdfDocumentEditing.GetHistory(doc).UndoCount == history && PdfFormFieldEditing.GetFields(doc).Length == FieldCount;
        });

    /// <summary>A field stored directly in the root fields array is read but cannot be renamed in place.</summary>
    [Test]
    public void InlineFieldsAreRefusedWithoutAnEdit() =>
        Gen.Bool.Sample(static partial =>
        {
            using var doc = StructureDocuments.Open("/AcroForm << /Fields [<< /FT /Tx /T (a) /Subtype /Widget /Rect [0 0 1 1] >>] >>");
            var move = partial ? PdfFormFieldRenaming.RenameFieldPartial(doc, "a", "b") : PdfFormFieldRenaming.RenameField(doc, "a", "b");
            return !move.Renamed && move.UpdatedReferences == 0 && PdfFormFieldEditing.GetField(doc, "a") is not null;
        });

    /// <summary>A move between parents carries the old parent's field defaults without overwriting a local value.</summary>
    [Test]
    public void MovingFieldPreservesInheritedDefaults() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (suffix, local) =>
        {
            var destination = $"new{suffix}.leaf";
            var tooltip = local ? "/TU (local tip)" : string.Empty;
            using var doc = StructureDocuments.Open(
                "/AcroForm << /Fields [4 0 R] >>",
                "<< /T (old) /FT /Tx /DA (/Helv 11 Tf) /TU (old tip) /Kids [5 0 R] >>",
                $"<< /T (leaf) /Parent 4 0 R /Subtype /Widget /V (value) /Rect [0 0 1 1] {tooltip} >>");
            var moved = PdfFormFieldRenaming.RenameField(doc, "old.leaf", destination);
            var details = PdfFormFieldEditing.GetField(doc, destination);
            if (details is null || !moved.Renamed || details.DefaultAppearance != "/Helv 11 Tf" || details.Tooltip != (local ? "local tip" : "old tip"))
            {
                return false;
            }

            var atRoot = PdfFormFieldRenaming.RenameField(doc, destination, "root");
            return atRoot.Renamed && PdfFormFieldRenaming.RenameField(doc, "root", destination).Renamed
                && PdfFormFieldEditing.GetField(doc, destination)!.Value == "value";
        });
}
