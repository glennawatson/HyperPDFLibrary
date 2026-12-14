// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Conformance;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks field edits involving widgets, appearance attributes, rejected requests and undo.</summary>
public sealed class PdfFormFieldEditingFuzzTests
{
    /// <summary>The generated document count per property.</summary>
    private const int Samples = 32;

    /// <summary>A change that would introduce an action into a PDF/A document leaves the field untouched.</summary>
    [Test]
    public void ClaimedDocumentsKeepTheirActionRestrictions() =>
        Gen.Byte.Sample(static seed =>
        {
            const int part = 2;
            var pdf = ConformancePdf.Page();
            ConformancePdf.Claim(pdf, part, "B", null);
            using var doc = PdfDocumentReader.Open(pdf.ToBytes(), null);
            var field = FormDesignDocuments.Field(PdfFieldType.PushButton, "save", 0);
            _ = PdfFormFieldCreation.CreateField(doc, field);
            var action = new PdfFieldActions { Activate = seed.ToString(CultureInfo.InvariantCulture) };
            var result = PdfFormFieldEditing.ChangeField(doc, field.Name, new() { Actions = action });
            return !result.Applied && result.Reason!.Contains("PDF/A", StringComparison.Ordinal)
                && PdfFormFieldEditing.GetField(doc, field.Name)!.Actions?.Activate != action.Activate;
        });

    /// <summary>Only the selected widget moves; a missing widget cannot change any attributes or add an undo entry.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task WidgetEditsChangeOnlyTheSelectedRectangle() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).SampleAsync(
            static async (second, asynchronous, offset) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                using var budget = FuzzInputs.Budget();
                var token = budget.Token;
                const string name = "group.box";
                var definition = FormDesignDocuments.Text(name, 0) with { Widgets = [FormDesignDocuments.Place(0, 0), FormDesignDocuments.Place(0, 1)] };
                _ = PdfFormFieldCreation.CreateField(doc, definition);
                var slot = second ? 1 : 0;
                var newBounds = new PdfRectangle(offset, offset, offset + 1, offset + 1);
                var move = asynchronous ? await PdfFormFieldEditing.SetWidgetBoundsAsync(doc, name, slot, newBounds, token) : PdfFormFieldEditing.SetWidgetBounds(doc, name, slot, newBounds);
                await Assert.That(move.ThrowIfRefused().Applied).IsTrue();
                var details = (await PdfFormFieldEditing.GetFieldsAsync(doc, token)).Single();
                await Assert.That(details.Widgets[slot].Bounds).IsEqualTo(newBounds);
                await Assert.That(details.Widgets[1 - slot].Bounds).IsEqualTo(definition.Widgets[1 - slot].Bounds);
                var history = PdfDocumentEditing.GetHistory(doc).UndoCount;
                var rejected = await PdfFormFieldEditing.SetWidgetBoundsAsync(doc, name, second ? -1 : details.Widgets.Length, newBounds, token);
                await Assert.That(rejected.Applied).IsFalse();
                await Assert.That(() => rejected.ThrowIfRefused()).Throws<InvalidOperationException>();
                await Assert.That((await PdfFormFieldEditing.SetWidgetBoundsAsync(doc, name, slot, default, token)).Applied).IsFalse();
                await Assert.That((await PdfFormFieldEditing.ChangeFieldAsync(doc, "missing", new(), token)).Applied).IsFalse();
                await Assert.That((await PdfFormFieldEditing.ChangeFieldAsync(doc, name, new() { MaxLength = -1 }, token)).Applied).IsFalse();
                await Assert.That(PdfDocumentEditing.GetHistory(doc).UndoCount).IsEqualTo(history);
                await Assert.That(PdfDocumentEditing.Undo(doc)).IsTrue();
                await Assert.That(PdfFormFieldEditing.GetField(doc, name)!.Widgets[slot].Bounds).IsEqualTo(definition.Widgets[slot].Bounds);
            },
            iter: Samples);

    /// <summary>Colour, caption and a replacement action are read back from the changed push button, including transparent colours.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public Task ButtonEditsPreserveLookAndAction() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).SampleAsync(
            static async (transparent, script, seed) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                using var budget = FuzzInputs.Budget();
                var definition = FormDesignDocuments.Field(PdfFieldType.PushButton, "save", 0);
                _ = PdfFormFieldCreation.CreateField(doc, definition);
                var label = string.Create(CultureInfo.InvariantCulture, $"Button {seed}");
                var action = script ? new PdfFieldActions { Activate = label } : new PdfFieldActions { ActivateUri = "https://example.test/" };
                var changes = new PdfFieldChanges
                {
                    Caption = label,
                    Tooltip = label,
                    BorderStyle = PdfFieldBorderStyle.Dashed,
                    BorderWidth = seed,
                    BackgroundColor = transparent ? PdfFieldColor.Transparent : PdfFieldColor.White,
                    BorderColor = PdfFieldColor.Black,
                    Actions = action,
                };
                var applied = await PdfFormFieldEditing.ChangeFieldAsync(doc, definition.Name, changes, budget.Token);
                await Assert.That(applied.Applied).IsTrue();
                using var saved = PdfDocumentReader.Open(FormDesignDocuments.SaveCompact(doc), null);
                var details = (await PdfFormFieldEditing.GetFieldsAsync(saved, budget.Token)).Single();
                await Assert.That(details.Caption).IsEqualTo(label);
                await Assert.That(details.Tooltip).IsEqualTo(label);
                await Assert.That(details.BorderWidth).IsEqualTo((float)seed);
                await Assert.That(details.BorderStyle).IsEqualTo(changes.BorderStyle);
                await Assert.That(details.BackgroundColor).IsEqualTo(changes.BackgroundColor);
                await Assert.That(details.Actions).IsEqualTo(action);
            },
            iter: Samples);

    /// <summary>Inline widgets, inline fields and noneditable groups are refused rather than silently rewritten.</summary>
    [Test]
    public void UnsupportedFieldsAreNotModified() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (inlineField, inlineWidget, bounds) =>
        {
            const string widget = "<< /Subtype /Widget /Rect [0 0 20 10] /Parent 4 0 R >>";
            var kids = inlineWidget ? widget : "5 0 R";
            var field = $"<< /T (entry) /FT /Tx /Kids [{kids}] >>";
            using var doc = StructureDocuments.OpenPage(
                $"/AcroForm << /Fields [{(inlineField ? field : "4 0 R")}] >>",
                $"/Annots [{kids}]",
                field,
                widget);
            var result = bounds ? PdfFormFieldEditing.SetWidgetBounds(doc, "entry", 0, FormDesignDocuments.Box(0)) : PdfFormFieldEditing.ChangeField(doc, "entry", new() { Value = "ok" });
            return result.Applied == (!inlineField && !inlineWidget);
        });

    /// <summary>Valid rectangles need finite extents rather than a finite sum of four unrelated coordinates.</summary>
    [Test]
    public void FiniteDimensionsAllowLargeOffsets() =>
        Gen.Bool.Sample(static horizontal =>
        {
            var previous = float.BitDecrement(float.MaxValue);
            var box = horizontal ? new PdfRectangle(previous, 0, float.MaxValue, 1) : new PdfRectangle(0, previous, 1, float.MaxValue);
            return FormFieldArguments.CanPlace(box) && !FormFieldArguments.CanPlace(new(0, 1, 1, 1)) && !FormFieldArguments.CanPlace(new(-float.MaxValue, 0, float.MaxValue, 1))
                && !FormFieldArguments.CanPlace(new(0, -float.MaxValue, 1, float.MaxValue));
        });
}
