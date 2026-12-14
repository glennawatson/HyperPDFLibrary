// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.PdfUa;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Accessibility;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which visible annotations may receive an Annot tag and which must retain their existing status.</summary>
public sealed class PdfUaAnnotationTaggingFuzzTests
{
    /// <summary>The hidden and no-view flags that make an annotation ineligible for an automatic tag.</summary>
    private const int HiddenOrNoView = 0x22;

    /// <summary>The number of elements in the reference search test.</summary>
    private const int RootAndChild = 2;

    /// <summary>A reference is collected only if its target is valid and its parent is within the search budget.</summary>
    [Test]
    public void ObjectReferencesRespectTheVisitBudget() =>
        Gen.Select(Gen.Bool, Gen.Int[1, int.MaxValue], Gen.Int[0, RootAndChild]).Sample(static (valid, number, initial) =>
        {
            using var document = StructureDocuments.Open(string.Empty);
            var root = new PdfStructureElement(document.Catalog, default, null);
            var child = new PdfStructureElement(document.Catalog, default, root);
            root.AddKid(new(PdfStructureKidKind.Element, null, -1, -1, default, default));
            root.AddKid(new(PdfStructureKidKind.Element, child, -1, -1, default, default));
            child.AddKid(new(PdfStructureKidKind.Object, null, -1, -1, valid ? new(number, 0) : default, default));
            var seen = new HashSet<int>();
            var budget = initial;
            PdfUaAnnotationTagging.CollectReferences(root, seen, ref budget);
            return valid && initial > 1 ? seen.SetEquals([number]) : seen.Count == 0;
        });

    /// <summary>Annotation tagging without an indirect structure root cannot add annotation tags or change the page.</summary>
    [Test]
    public void MissingOrDirectStructureRootCannotStoreTags() =>
        Gen.OneOf(string.Empty, "/StructTreeRoot << /Type /StructTreeRoot /K [] >>").Sample(static root =>
        {
            using var document = StructureDocuments.OpenPage(root, "/Annots [4 0 R]", "<< /Subtype /Text /Contents (Note) >>");
            using var budget = FuzzInputs.Budget();
            using var edit = StoreTransactions.BeginTransaction(document.Objects, "Check structure root");
            PdfUaRepairs.Run(document.Objects, edit, [PdfUaRequirement.StructureReferences, PdfUaRequirement.AnnotationTagged, PdfUaRequirement.Title], budget.Token);
            return edit.ChangedCount == 0;
        });

    /// <summary>A described, visible annotation may be tagged unless its subtype needs some other treatment.</summary>
    /// <param name="subtype">The annotation subtype.</param>
    /// <param name="eligible">Whether the subtype may receive an Annot tag.</param>
    [Test]
    [Arguments("Text", true)]
    [Arguments("Stamp", true)]
    [Arguments("Popup", false)]
    [Arguments("PrinterMark", false)]
    [Arguments("TrapNet", false)]
    [Arguments("Link", false)]
    [Arguments("Widget", false)]
    public void OnlyVisibleDescribedAnnotationsGainTags(string subtype, bool eligible) =>
        Gen.Select(Gen.Byte, Gen.OneOf(string.Empty, "/Contents ()", "/Contents (A note)")).Sample((flags, description) =>
        {
            var spec = new AccessibilitySpec
            {
                Layout = (pdf, parent) =>
                {
                    _ = AccessibilityPdfs.AddAnnotation(pdf, string.Create(CultureInfo.InvariantCulture, $"/Rect [0 0 10 10] /Subtype /{subtype} /F {flags} {description}"));
                    return AccessibilityPdfs.DefaultLayout(pdf, parent);
                },
            };
            using var document = TaggedTestDocument.Open(AccessibilityPdfs.Build(spec));
            using var budget = FuzzInputs.Budget();
            using var edit = StoreTransactions.BeginTransaction(document.Objects, "Tag annotations");
            PdfUaRepairs.Run(document.Objects, edit, [PdfUaRequirement.AnnotationTagged, PdfUaRequirement.TabOrder], budget.Token);
            edit.Commit();
            var page = PdfDocumentPages.GetPage(document, 0).Dictionary;
            var annotation = page.GetArray(KnownName.Annots)!.GetDictionary(0)!;
            var tagged = PdfDocumentTagged.GetStructureTree(document)!.GetObjectParent(annotation) is not null;
            return page.IsName(KnownName.Tabs, KnownName.S) && tagged == (eligible && (flags & HiddenOrNoView) == 0 && description == "/Contents (A note)");
        });
}
