// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks merged widgets and cleanup after an indirect widget becomes unreadable.</summary>
public sealed class FormControlsFuzzTests
{
    /// <summary>Only matching appearance states count as checked, whether the widget uses a PDF name or a string.</summary>
    [Test]
    public void StringAndNameStatesSelectOnlyTheMatchingWidget() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (selected, literal) =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var widget = new PdfDictionary(doc.Objects);
            var ap = new PdfDictionary(doc.Objects);
            var normal = new PdfDictionary(doc.Objects);
            normal.Set(doc.Objects.Names.Intern("Yes"u8), PdfValue.FromInteger(1));
            ap.Set(KnownName.N, PdfValue.FromDictionary(normal));
            widget.Set(KnownName.AP, PdfValue.FromDictionary(ap));
            widget.Set(KnownName.Subtype, PdfValue.FromName(KnownName.Widget));
            using var controls = FormControls.Read(widget, default);
            if (controls.Count != 1 || controls[0].IsChecked(doc.Objects.Names))
            {
                return false;
            }

            var spelling = selected ? "Yes"u8 : "Off"u8;
            widget.Set(KnownName.AS, literal ? PdfValue.FromString(spelling.ToArray()) : PdfValue.FromName(doc.Objects.Names.Intern(spelling)));
            return controls[0].IsChecked(doc.Objects.Names) == selected;
        });

    /// <summary>A failed indirect lookup is propagated even after a direct widget has already been collected.</summary>
    /// <returns>The generated assertions.</returns>
    [Test]
    public Task DisposedInputsDoNotYieldPartiallyCollectedWidgets() =>
        Gen.Byte.SampleAsync(static async offset =>
        {
            PdfDictionary field;
            using (var doc = StructureDocuments.Open(string.Empty))
            {
                var store = doc.Objects;
                field = new(store);
                var direct = new PdfDictionary(store);
                direct.Set(KnownName.Subtype, PdfValue.FromName(KnownName.Widget));
                var kids = new PdfArray(store);
                kids.Add(PdfValue.FromDictionary(direct));
                kids.Add(PdfValue.FromReference(new(offset + 1, 0)));
                field.Set(KnownName.Kids, PdfValue.FromArray(kids));
            }

            await Assert.That(() => FormControls.Read(field, default).Dispose()).Throws<ObjectDisposedException>();
        });
}
