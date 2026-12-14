// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks reset, visibility and submission on a form that shares one field across pages.</summary>
public sealed class PdfFormActionsFuzzTests
{
    /// <summary>The number of pages and the widget count of the field.</summary>
    private const int Pages = 2;

    /// <summary>Requests HTML encoding.</summary>
    private const int Html = 0x04;

    /// <summary>Requests the GET method.</summary>
    private const int Get = 0x08;

    /// <summary>Requests XML form data.</summary>
    private const int Xfdf = 0x20;

    /// <summary>Requests the full PDF file.</summary>
    private const int Pdf = 0x100;

    /// <summary>The number of generated actions.</summary>
    private const int Samples = 32;

    /// <summary>A name or string default selects the matching appearance by its bytes. A stale default leaves every widget off.</summary>
    [Test]
    public void ButtonDefaultMatchesOnlyAnAvailableState() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (present, suffix) =>
        {
            using var doc = FormTestPdf.Open(FormTestPdf.Helvetica, "/FT /Btn /T (group.button) /AS /Off");
            using var budget = FuzzInputs.Budget();
            var form = PdfDocumentForms.GetForm(doc);
            var store = doc.Objects;
            byte[] spelling = [0xc3, 0xa9, suffix];
            var on = store.Names.Intern(spelling);
            var off = store.Names.Intern("Off"u8);
            var ap = new PdfDictionary(store);
            var normal = new PdfDictionary(store);
            ap.Set(KnownName.N, PdfValue.FromDictionary(normal));
            normal.Set(off, PdfValue.FromStream(new(new(store), [])));
            if (present)
            {
                normal.Set(on, PdfValue.FromStream(new(new(store), [])));
            }

            FormTestPdf.Annotation(doc).Set(KnownName.AP, PdfValue.FromDictionary(ap));
            foreach (var value in new[] { PdfValue.FromString(spelling), PdfValue.FromName(on), PdfValue.FromString([]), default })
            {
                FormTestPdf.Annotation(doc).Set(KnownName.DV, value);
                var expected = present && (value.Kind == PdfKind.Name || !value.AsStringBytes().IsEmpty) ? on : off;
                if (PdfFormActions.Reset(form, new(["group"], 0), budget.Token) != 1
                    || FormTestPdf.Annotation(doc).GetName(KnownName.V) != expected || FormTestPdf.Annotation(doc).GetName(KnownName.AS) != expected)
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>The include-empty flag does not override a field's no-export flag or its kind.</summary>
    [Test]
    public void SubmissionAndWidgetFlagsKeepTheirMeanings() =>
        FuzzShapes.Cycle(static shape => Gen.Select(
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()),
            Gen.Const(shape.Flag()))).Sample(static (export, includeEmpty, hasValue, limited) =>
        {
            var flags = PdfFieldFlags.ReadOnly | PdfFieldFlags.Required | PdfFieldFlags.Multiline | PdfFieldFlags.Comb;
            if (!export)
            {
                flags |= PdfFieldFlags.NoExport;
            }

            const int include = 2;
            foreach (var type in Enum.GetValues<PdfFieldType>())
            {
                var widget = new PdfFormWidget(0, 0, "a.b", type, default, hasValue ? "v" : string.Empty, false, [], -1, flags) { MaxLength = limited ? 1 : 0 };
                var accepted = type is not (PdfFieldType.Unknown or PdfFieldType.PushButton or PdfFieldType.Signature) && export && (hasValue || includeEmpty);
                if (!widget.IsReadOnly || !widget.IsRequired || !widget.IsMultiline || widget.IsComb != (type == PdfFieldType.Text && limited)
                    || PdfFormActions.IsSubmitted(widget, new(null, ["a"], includeEmpty ? include : 0)) != accepted
                    || PdfFormActions.IsSubmitted(widget, new(null, ["x", "a.c", "a.b.c"], include)))
                {
                    return false;
                }
            }

            return true;
        });

    /// <summary>Submission emits the field once, reset restores its default, and hiding updates both widgets.</summary>
    /// <returns>The asynchronous property checks.</returns>
    [Test]
    public Task SharedWidgetsRepresentOneSubmittedField() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.UShort, Gen.Const(shape.Flag()))).SampleAsync(
            static async (asynchronous, flags, excluded) =>
            {
                using var doc = FormDesignDocuments.OpenPlain(Pages);
                using var budget = FuzzInputs.Budget();
                var token = budget.Token;
                var form = PdfDocumentForms.GetForm(doc);
                var value = string.Create(CultureInfo.InvariantCulture, $"value {flags}");
                var text = FormDesignDocuments.Text("entry", 0) with
                {
                    DefaultValue = "default",
                    Widgets = [FormDesignDocuments.Place(0, 0), FormDesignDocuments.Place(1, 0)],
                    Actions = new() { Keystroke = value, Format = value, Validate = value, Calculate = value },
                };
                var field = await PdfFormFieldCreation.CreateFieldAsync(doc, text, token);
                _ = await PdfFormFieldCreation.CreateFieldAsync(doc, FormDesignDocuments.Field(PdfFieldType.PushButton, "push", 1) with { Caption = "send" }, token);
                _ = await PdfFormFieldCreation.CreateFieldAsync(doc, FormDesignDocuments.Field(PdfFieldType.Signature, "sign", 1) with { LockedFields = [text.Name] }, token);
                await Assert.That(PdfFormEditing.SetText(form, 0, field.Widgets[0].Index, value)).IsTrue();
                List<PdfWidgetScripts> scripts = [];
                PdfFormReading.GetScripts(form, 0, scripts);
                await Assert.That(scripts.Single(s => s.Name == text.Name).Keystroke).IsEqualTo(value);
                var hide = new HideAction([text.Name], true);
                var hidden = asynchronous ? await PdfFormAsync.SetHiddenAsync(form, hide, token) : PdfFormActions.SetHidden(form, hide);
                await Assert.That(hidden).IsEqualTo(Pages);
                var shown = await PdfFormAsync.SetHiddenAsync(form, hide with { Hide = false }, token);
                await Assert.That(shown).IsEqualTo(Pages);
                var action = new SubmitFormAction("https://example.test/form", [excluded ? "other" : text.Name], (flags & ~1) | (excluded ? 1 : 0));
                var result = asynchronous ? await PdfFormAsync.CreateSubmissionAsync(form, action, token) : PdfFormActions.CreateSubmission(form, action);
                await Assert.That(result.Fields.Single()).IsEqualTo(new(text.Name, value));
                await Assert.That(result.Url).IsEqualTo(action.Url);
                await Assert.That(result.IsHtml).IsEqualTo((flags & Html) != 0);
                await Assert.That(result.IsGet).IsEqualTo((flags & Get) != 0);
                await Assert.That(result.IsXfdf).IsEqualTo((flags & Xfdf) != 0);
                await Assert.That(result.IsPdf).IsEqualTo((flags & Pdf) != 0);
                var reset = new ResetFormAction([], 0);
                var changed = asynchronous ? await PdfFormAsync.ResetAsync(form, reset, token) : PdfFormActions.Reset(form, reset);
                await Assert.That(changed).IsEqualTo(1);
                await Assert.That(FormDesignDocuments.Widgets(doc, 1).Single().Value).IsEqualTo(text.DefaultValue);
            },
            iter: Samples);

    /// <summary>An action changes only the first page when a second page has no annotations.</summary>
    [Test]
    public void ActionsSkipPagesWithoutAnnotations() =>
        FuzzShapes.Cycle(static shape => Gen.Select(Gen.Const(shape.Flag()), Gen.Const(shape.Flag()))).Sample(static (hide, exclude) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(Pages);
            var form = PdfDocumentForms.GetForm(doc);
            const string name = "named";
            _ = PdfFormFieldCreation.CreateField(doc, FormDesignDocuments.Text(name, 0));
            using var budget = FuzzInputs.Budget();
            return PdfFormActions.Reset(form, new([name], exclude ? 1 : 0), budget.Token) == (exclude ? 0 : 1)
                && PdfFormActions.SetHidden(form, new([name], hide), budget.Token) == (hide ? 1 : 0);
        });

    /// <summary>Operations on a page without any form are no-ops, and its traversal orders are empty.</summary>
    [Test]
    public void MissingFormCannotBeChangedOrSubmitted() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (include, index) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            var form = PdfDocumentForms.GetForm(doc);
            using var budget = FuzzInputs.Budget();
            List<string> calculation = [];
            List<int> sequence = [];
            PdfFormOrder.GetCalculationOrder(form, calculation);
            PdfFormOrder.GetTabSequence(form, include ? -1 : 0, sequence);
            return !PdfFormReading.NeedAppearances(form) && !PdfFormEditing.SetText(form, 0, index, "value")
                && !PdfFormEditing.SetChecked(form, 0, index, include) && !PdfFormEditing.SelectOption(form, 0, index, 0)
                && !PdfFormEditing.RegenerateAppearance(form, 0, index) && !PdfFormImport.ImportValue(form, 0, index, ["missing"])
                && PdfFormActions.Reset(form, new([], 0), budget.Token) == 0 && PdfFormActions.SetHidden(form, new([], include), budget.Token) == 0
                && PdfFormActions.CreateSubmission(form, new(null, [], index), budget.Token).Fields.Length == 0 && calculation.Count == 0 && sequence.Count == 0;
        });
}
