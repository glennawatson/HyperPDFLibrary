// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Forms;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks the normal on-state and off-state streams drawn for a button.</summary>
public sealed class FormFieldAppearancesFuzzTests
{
    /// <summary>Both named and default on-states reuse the stream objects on successive redraws.</summary>
    [Test]
    public void ReattachingKeepsBothButtonStreams() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (custom, checkedState) =>
        {
            using var doc = FormDesignDocuments.OpenPlain(1);
            using var edit = PdfDocumentEditing.BeginEdit(doc, "Draw button states");
            var store = doc.Objects;
            var button = new PdfDictionary(store);
            button.Set(KnownName.Rect, PdfValue.FromArray(FormDesignDocuments.Box(0).ToArray(store)));
            var on = custom ? "Selected" : null;
            var key = store.Names.Intern(on ?? FormValues.DefaultOnState);
            var off = store.Names.Intern(FormValues.OffState);
            var request = new FormAppearanceRequest(PdfFieldType.CheckBox, default, button, on, CancellationToken.None);
            FormFieldAppearances.Attach(doc, edit, request, button, 0, null);
            var previous = button.GetDictionary(KnownName.AP)!.GetDictionary(KnownName.N)!;
            var selected = checkedState ? on ?? FormValues.DefaultOnState : null;
            FormFieldAppearances.Attach(doc, edit, request, button, 0, selected);
            var states = button.GetDictionary(KnownName.AP)!.GetDictionary(KnownName.N)!;
            return previous.GetRaw(key).Equals(states.GetRaw(key)) && previous.GetRaw(off).Equals(states.GetRaw(off))
                && states.GetStream(key) is not null && states.GetStream(off) is not null && button.GetName(KnownName.AS) == (checkedState ? key : off);
        });
}
