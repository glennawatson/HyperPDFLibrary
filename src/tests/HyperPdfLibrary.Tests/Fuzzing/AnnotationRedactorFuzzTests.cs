// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Annotations;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Redaction;
using HyperPdfLibrary.Tests.Document;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks that removing a widget also detaches its replies, pop-ups and empty form-field ancestors.</summary>
public sealed class AnnotationRedactorFuzzTests
{
    /// <summary>The parent field's object number.</summary>
    private const int Parent = 5;

    /// <summary>The unaffected sibling widget.</summary>
    private const int Sibling = 6;

    /// <summary>The number of removed annotations: a widget, its reply and that reply's pop-up.</summary>
    private const int Removed = 3;

    /// <summary>The size of a pair of surviving entries.</summary>
    private const int Pair = 2;

    /// <summary>The number of generated field trees.</summary>
    private const int Samples = 32;

    /// <summary>The widget is the first indirect object after the page.</summary>
    private const int Widget = 4;

    /// <summary>Widget parents may be deeper than the interpreter's graphics nesting limit, or cyclic in a damaged document.</summary>
    [Test]
    public void DetachesDeepFieldsWithoutLoopingInCyclicTrees() =>
        Gen.Select(Gen.Int[1, Samples + Samples], Gen.Bool).Sample(
            static (depth, cycle) =>
            {
                var nodes = new string[depth + 1];
                nodes[0] = "<< /Subtype /Widget /Rect [0 0 0 0] /Parent 5 0 R >>";
                for (var i = 1; i <= depth; i++)
                {
                    var parent = Widget + i + 1;
                    if (i == depth)
                    {
                        parent = cycle ? Widget : 0;
                    }

                    var entry = parent == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"/Parent {parent} 0 R");
                    nodes[i] = string.Create(CultureInfo.InvariantCulture, $"<< /Kids [{Widget + i - 1} 0 R] {entry} >>");
                }

                if (cycle)
                {
                    nodes[0] = string.Create(CultureInfo.InvariantCulture, $"<< /Subtype /Widget /Rect [0 0 0 0] /Parent 5 0 R /Kids [{Widget + depth} 0 R] >>");
                }

                var form = string.Create(CultureInfo.InvariantCulture, $"/AcroForm << /Fields [{Widget + depth} 0 R] >>");
                using var document = StructureDocuments.OpenPage(form, "/Annots [4 0 R]", nodes);
                var tally = new RedactionTally();
                using var edit = StoreTransactions.BeginTransaction(document.Objects, "Remove field tree");
                AnnotationRedactor.Run(edit, document, 0, [new(-1, -1, 1, 1)], PdfRedactionAnnotationMode.RemoveTouched, tally);
                edit.Commit();
                var fields = document.Catalog.GetDictionary(KnownName.AcroForm)!.GetArray(KnownName.Fields)!;
                return tally.AnnotationsRemoved == 1 && StructureDocuments.Dictionary(document, Widget + depth).GetArray(KnownName.Kids)!.Count == 0
                    && fields.Count == 0;
            },
            iter: Samples);

    /// <summary>Missing annotations, incomplete form entries and missing parents do not prevent removal of a touched widget.</summary>
    [Test]
    public void HandlesMissingFormEntries() =>
        Gen.Select(Gen.Bool, Gen.OneOf(string.Empty, "/AcroForm << >>"), Gen.OneOf(string.Empty, "/Parent 5 0 R", "/Parent 6 0 R")).Sample(
            static (annotated, catalog, parent) =>
            {
                using var document = StructureDocuments.OpenPage(catalog, annotated ? "/Annots [4 0 R]" : string.Empty, $"<< /Subtype /Widget {parent} /Rect [0 0 1 1] >>", "<< >>");
                using var edit = StoreTransactions.BeginTransaction(document.Objects, "Remove widget");
                var tally = new RedactionTally();
                AnnotationRedactor.Run(edit, document, 0, [new(0, 0, 1, 1)], PdfRedactionAnnotationMode.RemoveTouched, tally);
                edit.Commit();
                return tally.AnnotationsRemoved == (annotated ? 1 : 0);
            },
            iter: Samples);

    /// <summary>The mode selects only overlapping annotations of a permitted subtype, never an annotation with no rectangle.</summary>
    [Test]
    public void RespectsModesAndMissingRectangles() =>
        Gen.Select(Gen.OneOf(Enum.GetValues<PdfRedactionAnnotationMode>()), Gen.Bool, Gen.Bool).Sample(
            static (mode, link, rect) =>
            {
                using var document = StructureDocuments.OpenPage(string.Empty, $"/Annots [<< /Subtype /{(link ? "Link" : "Text")} {(rect ? "/Rect [0 0 1 1]" : string.Empty)} >>]");
                using var edit = StoreTransactions.BeginTransaction(document.Objects, "Remove annotation");
                var tally = new RedactionTally();
                AnnotationRedactor.Run(edit, document, 0, [new(0, 0, 1, 1)], mode, tally);
                edit.Commit();
                return tally.AnnotationsRemoved == (rect && mode != PdfRedactionAnnotationMode.Keep && (link || mode != PdfRedactionAnnotationMode.RemoveLinks) ? 1 : 0);
            },
            iter: Samples);

    /// <summary>A surviving sibling keeps its parent, while removing the last child unlists its field from either form representation.</summary>
    /// <returns>The property checks.</returns>
    [Test]
    public Task PrunesOnlyEmptyWidgetAncestors() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Byte).SampleAsync(
            static async (sibling, indirect, size) =>
            {
                const string form = "<< /Fields [5 0 R 9 0 R] >>";
                using var document = StructureDocuments.OpenPage(
                    $"/AcroForm {(indirect ? "10 0 R" : form)}",
                    "/Annots [8 0 R 7 0 R 4 0 R 6 0 R null]",
                    "<< /Subtype /Widget /Parent 5 0 R /Rect [0 0 1 1] >>",
                    $"<< /FT /Tx /T (Parent) /Kids [{(sibling ? "4 0 R 6 0 R" : "4 0 R")}] >>",
                    "<< /Subtype /Widget /Rect [300 300 310 310] >>",
                    "<< /Subtype /Text /IRT 4 0 R /Rect [300 300 310 310] >>",
                    "<< /Subtype /Popup /Parent 7 0 R /Rect [300 300 310 310] >>",
                    "<< /FT /Tx /T (Other) >>",
                    form);
                var tally = new RedactionTally();
                var edit = StoreTransactions.BeginTransaction(document.Objects, "Remove annotations");
                AnnotationRedactor.Run(edit, document, 0, [new(0, 0, size + 1, size + 1)], PdfRedactionAnnotationMode.RemoveTouched, tally);
                edit.Commit();
                var store = document.Objects;
                var fields = store.Catalog.GetDictionary(KnownName.AcroForm)!.GetArray(KnownName.Fields)!;
                var kids = StructureDocuments.Dictionary(document, Parent).GetArray(KnownName.Kids)!;
                var kept = PdfPageAnnotations.GetArray(store, PdfDocumentPages.GetPage(document, 0))!;
                await Assert.That(tally.AnnotationsRemoved).IsEqualTo(Removed);
                await Assert.That(kept.Count).IsEqualTo(Pair);
                await Assert.That(kept.GetRaw(0).AsReference().Number).IsEqualTo(Sibling);
                await Assert.That(kids.Count).IsEqualTo(sibling ? 1 : 0);
                await Assert.That(fields.Count).IsEqualTo(sibling ? Pair : 1);
                await Assert.That(fields.GetRaw(0).AsReference().Number == Parent).IsEqualTo(sibling);
            },
            iter: Samples);
}
