// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Navigation;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks non-navigation actions as data. Each action reads only the entries applicable to its subtype.</summary>
public sealed class PdfDocumentActionTypesFuzzTests
{
    /// <summary>The action types beyond navigation.</summary>
    private static readonly string[] SubtypeNames =
    [
        "SubmitForm", "ResetForm", "ImportData", "Hide", "Sound", "Movie", "Rendition", "Trans", "GoTo3DView", "RichMediaExecute", "SetOCGState",
        "Thread", "GoToDp",
    ];

    /// <summary>Mixed field targets preserve the order of strings and qualified names, including a cyclic parent.</summary>
    [Test]
    public void ActionsKeepOnlyNamedFields() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (array, flags) =>
        {
            const string list = "[(literal) 4 0 R null << >>]";
            using var doc = StructureDocuments.Open(
                string.Create(CultureInfo.InvariantCulture, $"/OpenAction << /T {(array ? list : "4 0 R")} /Fields {list} /Flags {flags} >>"),
                "<< /T (child) /Parent 5 0 R >>",
                "<< /T (root) /Parent 4 0 R >>");
            var action = doc.Catalog.GetDictionary(KnownName.OpenAction)!;
            var submit = (SubmitFormAction)PdfDocumentActionTypes.ReadExtendedAction(doc, action, "SubmitForm").Value!;
            var reset = (ResetFormAction)PdfDocumentActionTypes.ReadExtendedAction(doc, action, "ResetForm").Value!;
            var hide = (HideAction)PdfDocumentActionTypes.ReadExtendedAction(doc, action, "Hide").Value!;
            var blank = new PdfDictionary(doc.Objects);
            return submit.Fields is ["literal", "root.child"] && reset.Fields.SequenceEqual(submit.Fields) && reset.Flags == flags && submit.Flags == flags
                && (array ? hide.Targets.SequenceEqual(reset.Fields) : hide.Targets is ["root.child"])
                && PdfDocumentActionTypes.ReadExtendedAction(doc, blank, "Hide").Value is HideAction { Targets.Length: 0 }
                && PdfDocumentActionTypes.ReadExtendedAction(doc, blank, "ResetForm").Value is ResetFormAction { Fields.Length: 0 };
        });

    /// <summary>A name that differs from every known one by a single character selects no action.</summary>
    [Test]
    public void OnlyExactNamesSelectAnAction() =>
        Gen.Char["#_!~"].Sample(static other =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var empty = new PdfDictionary(doc.Objects);
            foreach (var name in SubtypeNames)
            {
                if (PdfDocumentActionTypes.ReadExtendedAction(doc, empty, name).Value is UnsupportedAction && name != "Trans")
                {
                    return false;
                }

                for (var at = 0; at < name.Length; at++)
                {
                    var changed = string.Concat(name.AsSpan(0, at), [other], name.AsSpan(at + 1));
                    var longer = string.Concat(name, [other]);
                    if (PdfDocumentActionTypes.ReadExtendedAction(doc, empty, changed).Value is not UnsupportedAction
                        || PdfDocumentActionTypes.ReadExtendedAction(doc, empty, longer).Value is not UnsupportedAction)
                    {
                        return false;
                    }
                }
            }

            return PdfDocumentActionTypes.ReadExtendedAction(doc, empty, string.Empty).Value is UnsupportedAction;
        });

    /// <summary>The field ancestry limit counts unnamed parents too.</summary>
    [Test]
    public void DeepUnnamedParentsCannotExposeAnOutOfRangeFieldName() =>
        Gen.Byte.Sample(static extra =>
        {
            using var doc = StructureDocuments.Open(string.Empty);
            var store = doc.Objects;
            var head = new PdfDictionary(store);
            var tail = head;
            for (var i = 0; i < PdfDocumentContent.MaxFieldDepth + extra; i++)
            {
                var next = new PdfDictionary(store);
                tail.Set(KnownName.Parent, PdfValue.FromDictionary(next));
                tail = next;
            }

            tail.Set(KnownName.T, PdfValue.FromString("unreachable"u8.ToArray()));
            var hide = new PdfDictionary(store);
            hide.Set(KnownName.T, PdfValue.FromDictionary(head));
            return PdfDocumentActionTypes.ReadExtendedAction(doc, hide, "Hide").Value is HideAction { Targets.Length: 0 };
        });

    /// <summary>Media actions resolve optional dictionaries and keep the documented defaults when none are present.</summary>
    [Test]
    public void MediaActionsReadTheirOwnParameters() =>
        Gen.Select(Gen.Bool, Gen.Byte).Sample(static (present, operation) =>
        {
            var extra = present ? "/R << /S /MR >> /V << /XN (view) >> /CMD << /C (start) /A [] >> /Trans << /S /Fly >> /Operation /Stop /Sound 4 0 R" : "/V (view)";
            using var doc = StructureDocuments.Open(
                string.Create(CultureInfo.InvariantCulture, $"/OpenAction << /OP {operation} {extra} >>"),
                "<< /Length 0 /R 8000 >>\nstream\n\nendstream");
            var action = doc.Catalog.GetDictionary(KnownName.OpenAction)!;
            var sound = (SoundAction)PdfDocumentActionTypes.ReadExtendedAction(doc, action, "Sound").Value!;
            var movie = (MovieAction)PdfDocumentActionTypes.ReadExtendedAction(doc, action, "Movie").Value!;
            var rendition = (RenditionAction)PdfDocumentActionTypes.ReadExtendedAction(doc, action, "Rendition").Value!;
            var view = (GoTo3DViewAction)PdfDocumentActionTypes.ReadExtendedAction(doc, action, "GoTo3DView").Value!;
            var rich = (RichMediaExecuteAction)PdfDocumentActionTypes.ReadExtendedAction(doc, action, "RichMediaExecute").Value!;
            var effect = PdfDocumentActionTypes.ReadExtendedAction(doc, action, "Trans").Value;
            return (sound.Sound is not null) == present && movie.Operation == (present ? "Stop" : "Play") && rendition.Operation == operation
                && (rendition.Rendition is not null) == present && (view.View is not null) == present && view.ViewSelector == (present ? null : "view")
                && rich.Command == (present ? "start" : null) && (rich.Arguments is not null) == present && (effect is TransAction) == present;
        });

    /// <summary>Thread selectors distinguish numbers, titles and dictionaries. Layer groups stay with the preceding mode.</summary>
    [Test]
    public void ThreadAndLayerSelectorsKeepTheirKinds() =>
        Gen.Select(Gen.Bool, Gen.Bool).Sample(static (numeric, named) =>
        {
            var selector = numeric ? "1" : "<< >>";
            if (named && !numeric)
            {
                selector = "(article)";
            }

            using var doc = StructureDocuments.Open(
                $"/OpenAction << /D {selector} /B {(numeric ? "1" : "null")} /State [3 0 R /ON 4 0 R null /OFF 3 0 R] /F (book.pdf) /Dp << >> >>",
                "<< >>");
            var action = doc.Catalog.GetDictionary(KnownName.OpenAction)!;
            var thread = (ThreadAction)PdfDocumentActionTypes.ReadExtendedAction(doc, action, "Thread").Value!;
            var state = (SetOcgStateAction)PdfDocumentActionTypes.ReadExtendedAction(doc, action, "SetOCGState").Value!;
            return thread.ThreadIndex == (numeric ? 1 : null) && thread.BeadIndex == thread.ThreadIndex && (thread.Thread is not null) == (!numeric && !named)
                && thread.ThreadTitle == (!numeric && named ? "article" : null) && state.Changes is [{ Mode: "ON", Groups.Length: 1 }, { Mode: "OFF", Groups.Length: 1 }]
                && PdfDocumentActionTypes.ReadExtendedAction(doc, action, "GoToDp").Value is GoToDpAction { Part: not null }
                && PdfDocumentActionTypes.ReadExtendedAction(doc, action, "ImportData").Value is ImportDataAction { File: "book.pdf" }
                && PdfDocumentActionTypes.ReadExtendedAction(doc, action, "Missing").Value is UnsupportedAction { Subtype: "Missing" };
        });
}
