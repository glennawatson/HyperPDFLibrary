// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the stored field values, appearance states and visible selections after interactive edits.</summary>
public sealed class PdfFormEditingFuzzTests
{
    /// <summary>The number of generated forms for each model.</summary>
    private const int Samples = 32;

    /// <summary>Editable combo boxes accept an export, label or new text. A new value clears the previous index.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task TypedChoicesAgreeWithSelection() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()), Gen.Byte)).SampleAsync(
            static async (editable, locked, suffix) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(1);
                using var budget = FuzzInputs.Budget();
                var form = PdfDocumentForms.GetForm(doc);
                var label = string.Create(CultureInfo.InvariantCulture, $"Choice {suffix}");
                const string export = "export";
                const string free = "typed";
                var flags = (editable ? PdfFieldFlags.Edit : PdfFieldFlags.None) | (locked ? PdfFieldFlags.ReadOnly : PdfFieldFlags.None);
                var definition = FormDesignDocuments.Field(PdfFieldType.ComboBox, "pick", 0) with
                {
                    Options = [new(export, label), PdfFieldOption.FromValue(free)],
                    Flags = flags,
                };
                var created = PdfFormFieldCreation.CreateField(doc, definition);
                var index = created.Widgets.Single().Index;
                await Assert.That(PdfFormEditing.SelectOption(form, 0, index, 1)).IsEqualTo(!locked);
                await Assert.That(PdfFormEditing.SelectOption(form, 0, index, -1)).IsFalse();
                await Assert.That(PdfFormEditing.SetText(form, 0, index, export)).IsEqualTo(editable && !locked);
                await Assert.That(PdfFormEditing.SetText(form, 0, index, label)).IsEqualTo(editable && !locked);
                if (editable && !locked)
                {
                    await Assert.That(FormDesignDocuments.Widgets(doc, 0).Single().SelectedOption).IsEqualTo(0);
                    await Assert.That(PdfFormEditing.SetText(form, 0, index, "not an option")).IsTrue();
                    var widget = FormDesignDocuments.Widgets(doc, 0).Single();
                    await Assert.That(widget.Value).IsEqualTo("not an option");
                    await Assert.That(widget.SelectedOption).IsEqualTo(-1);
                }

                await Assert.That(await PdfFormAsync.RegenerateAppearanceAsync(form, 0, index, budget.Token)).IsTrue();
            },
            iter: Samples);

    /// <summary>A checked widget and its field agree, including fields whose buttons use positional names.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public Task ClearedCheckBoxDoesNotKeepItsSelectedValue() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).SampleAsync(
            static async (options, hasAppearance, rollover, locked) =>
            {
                const string off = "Off";
                var fallback = rollover ? "/AP << /R << >> >>" : string.Empty;
                var appearance = hasAppearance ? "/AP << /N << /Off 0 /Yes 1 >> >>" : fallback;
                using var doc = StructureDocuments.OpenPage(
                    "/AcroForm << /Fields [4 0 R] >>",
                    "/Annots [4 0 R]",
                    $"<< /T (check) /FT /Btn /Subtype /Widget /Rect [0 0 16 16] /AS (Off) /V /Off /Ff {(locked ? 1 : 0)} {appearance} {(options ? "/Opt [(accepted)]" : string.Empty)} >>");
                var form = PdfDocumentForms.GetForm(doc);
                await Assert.That(PdfFormEditing.SetChecked(form, 0, 0, false)).IsTrue();
                await Assert.That(PdfFormEditing.SetChecked(form, 0, 0, true)).IsEqualTo(!locked);
                if (!locked)
                {
                    var widget = FormDesignDocuments.Widgets(doc, 0).Single();
                    await Assert.That(widget.IsChecked).IsTrue();
                    await Assert.That(widget.Value).IsEqualTo(options ? "accepted" : "Yes");
                    await Assert.That(PdfFormEditing.SetChecked(form, 0, 0, false)).IsTrue();
                }

                var field = doc.Catalog.GetDictionary(KnownName.AcroForm)!.GetArray(KnownName.Fields)!.GetDictionary(0)!;
                await Assert.That(doc.Objects.Names.GetString(field.GetName(KnownName.V))).IsEqualTo(off);
                await Assert.That(FormDesignDocuments.Widgets(doc, 0).Single().IsChecked).IsFalse();
            },
            iter: Samples);

    /// <summary>Plain and rich fields count characters, not the UTF-16 units used to store them.</summary>
    [Test]
    public void CharacterLimitsPreserveSurrogatePairs() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (rich, suffix) =>
        {
            const string face = "😀";
            var text = face + (char)('A' + suffix);
            using var doc = FormDesignDocuments.OpenPlain(1);
            var definition = FormDesignDocuments.Text("input", 0) with
            {
                Flags = rich ? PdfFieldFlags.RichTextOrRadiosInUnison : PdfFieldFlags.None,
                MaxLength = 1,
                Value = face,
            };
            _ = Assert.Throws<ArgumentException>(() => FormFieldArguments.Check(doc, definition with { Value = text }));
            var created = PdfFormFieldCreation.CreateField(doc, definition);
            var form = PdfDocumentForms.GetForm(doc);
            if (!PdfFormEditing.SetText(form, 0, created.Widgets.Single().Index, text))
            {
                return false;
            }

            using var saved = PdfDocumentReader.Open(FormDesignDocuments.SaveCompact(doc), null);
            var field = saved.Catalog.GetDictionary(KnownName.AcroForm)!.GetArray(KnownName.Fields)!.GetDictionary(0)!;
            var rv = field.GetStringBytes(saved.Objects.Names.Intern("RV"));
            const string pair = face + face;
            return FormDesignDocuments.Widgets(saved, 0).Single().Value == face
                && (rich ? PdfText.Decode(rv).Contains(face, StringComparison.Ordinal) : rv.IsEmpty)
                && FormFieldArguments.PrefixLength(pair, pair.Length - 1) == pair.Length;
        });

    /// <summary>A missing reference cannot create an appearance or write a button state to another object.</summary>
    [Test]
    public void MissingWidgetReferencesLeaveTheFormUnchanged() =>
        Gen.Select(Gen.Byte, Gen.Bool).Sample(static (seed, requested) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var form = PdfDocumentForms.GetForm(doc);
            var store = doc.Objects;
            var id = new PdfObjectId(int.MaxValue - seed, 0);
            var dictionary = new PdfDictionary(store);
            var widget = new ResolvedWidget(0, 0, dictionary, id, dictionary, id, PdfFieldType.CheckBox, default);
            var controls = FormControls.Read(dictionary, id);
            var edit = new FormEdit(store);
            try
            {
                PdfFormEditing.RegenerateAppearances(form, widget, CancellationToken.None);
                PdfFormEditing.StoreAppearance(form, ref edit, new(dictionary, id), new(new(store), []));
                PdfFormEditing.SetControl(form, ref edit, widget, new(dictionary, id), requested);
                return !PdfFormEditing.ApplyCheck(form, widget, ref controls, 0, requested)
                    && !PdfFormEditing.SetChecked(form, widget, ref controls, requested) && form.Drawn.Count == 0;
            }
            finally
            {
                controls.Dispose();
                edit.Dispose();
            }
        });

    /// <summary>Button peers follow a selection only when their export value and on-state match in unison mode.</summary>
    [Test]
    public void PeerStatesFollowTheirGroupRules() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (unison, samePosition, requested, matchExport, matchState) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var names = doc.Objects.Names;
            var first = names.Intern("one");
            var second = names.Intern("two");
            var exports = new ButtonNames(first, matchExport ? first : second);
            var states = new ButtonNames(first, matchState ? first : second);
            bool? expected = requested ? false : null;
            if (unison ? matchExport && matchState : samePosition)
            {
                expected = requested;
            }

            return PdfFormEditing.NextState(unison, requested, 0, samePosition ? 0 : 1, exports, states) == expected;
        });

    /// <summary>Edits cannot publish into a direct dictionary or into an indirect object that contains another reference.</summary>
    [Test]
    public void IndirectAliasAndDirectWidgetCannotBeOverwritten() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (direct, choice) =>
        {
            var widget = $"<< /T (entry) /FT /{(choice ? "Ch" : "Tx")} /Subtype /Widget /Opt [(one)] >>";
            var id = direct ? widget : "4 0 R";
            using var doc = StructureDocuments.OpenPage($"/AcroForm << /Fields [{id}] >>", $"/Annots [{id}]", "5 0 R", widget);
            var form = PdfDocumentForms.GetForm(doc);
            return !PdfFormEditing.SetText(form, 0, 0, "update") && !PdfFormEditing.SelectOption(form, 0, 0, 0)
                && FormDesignDocuments.Widgets(doc, 0).Single().Value.Length == 0;
        });
}
