// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Structure.Tagged;
using HyperPdfLibrary.Tests.Document;
using HyperPdfLibrary.Tests.Tagged;

namespace HyperPdfLibrary.Tests.Fuzzing;

/// <summary>Checks which objects a tagged page can attach and how they supply link destinations and field labels.</summary>
public sealed class TaggedObjectResolverFuzzTests
{
    /// <summary>The first extra object in the generated single-page file.</summary>
    private const int Target = 4;

    /// <summary>A widget without a tooltip uses the form's field name, or its partial name without a form. Other annotations have neither.</summary>
    [Test]
    public void ListedAnnotationsUseOnlyTheirOwnFieldInformation() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (form, widget, named) =>
        {
            using var doc = StructureDocuments.OpenPage(
                form ? "/AcroForm << /Fields [4 0 R] >>" : string.Empty,
                "/Annots [4 0 R]",
                $"<< /Type /Annot /Subtype /{(widget ? "Widget" : "Text")} /Rect [0 0 1 1] /FT /Tx {(named ? "/T (City)" : string.Empty)} >>");
            var resolver = new TaggedObjectResolver(doc, PdfDocumentPages.GetPage(doc, 0));
            var node = new PdfSemanticNode(PdfSemanticRole.Unknown, PdfNodeOrigin.Tagged, 0);
            resolver.Attach(node, new(PdfStructureKidKind.Object, null, 0, -1, new(Target, 0), default));
            var expected = widget && named ? "City" : node.FormField?.Name;
            return node.AnnotationId.Number == Target && node.FieldLabel == expected && (node.FormField is not null) == (form && widget);
        });

    /// <summary>A rectangle binds an annotation to the page list. Other objects use the page recorded in the structure kid.</summary>
    [Test]
    public void ObjectMustBelongToThePage() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.OneOf(string.Empty, "/A << >>", "/A << /S /URI /URI (address) >>")).Sample(static (rect, listed, onPage, action) =>
        {
            var annotations = listed ? "/Annots [null 4 0 R]" : string.Empty;
            var bounds = rect ? "/Rect [1 1 2 2]" : string.Empty;
            using var document = StructureDocuments.OpenPage(string.Empty, annotations, $"<< /Subtype /Link {action} {bounds} >>", "null");
            var resolver = new TaggedObjectResolver(document, PdfDocumentPages.GetPage(document, 0));
            var node = new PdfSemanticNode(PdfSemanticRole.Link, PdfNodeOrigin.Tagged, 0);
            var kid = new PdfStructureKid(PdfStructureKidKind.Object, null, onPage ? 0 : -1, -1, new(Target, 0), default);
            resolver.Attach(node, kid with { Object = new(Target + 1, 0) });
            resolver.Attach(node, kid);
            resolver.Attach(node, kid);
            var attached = rect ? listed : onPage;
            return node.AnnotationId.IsValid == attached && (node.Annotation is not null) == attached && node.Bounds.IsEmpty == !(attached && rect)
                && node.LinkUri == (attached && action.Contains("/URI", StringComparison.Ordinal) ? "address" : null);
        });

    /// <summary>A parent can supply the accessible tooltip, or just a partial field name when the widget is not in the form.</summary>
    [Test]
    public void UnlistedWidgetUsesInheritedLabel() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (tooltip, partial, cycle) =>
        {
            var label = tooltip ? "/TU (Tip)" : string.Empty;
            var parentName = partial ? "/T (Name)" : string.Empty;
            var parent = cycle ? "/Parent 5 0 R" : string.Empty;
            using var document = StructureDocuments.Open(string.Empty, "<< /Subtype /Widget /Parent 5 0 R >>", $"<< {label} {parentName} {parent} >>");
            var resolver = new TaggedObjectResolver(document, PdfDocumentPages.GetPage(document, 0));
            var node = new PdfSemanticNode(PdfSemanticRole.FormField, PdfNodeOrigin.Tagged, 0);
            resolver.Attach(node, new(PdfStructureKidKind.Object, null, 0, -1, new(Target, 0), default));
            var expected = tooltip ? "Tip" : null;
            expected ??= partial ? "Name" : null;
            return node.FormField is null && node.FieldLabel == expected;
        });

    /// <summary>A resolver reused across sibling nodes keeps widget and link identities separate.</summary>
    [Test]
    public void RepeatedPassesReturnTheListedWidget() =>
        Gen.Bool.Sample(static reverse =>
        {
            using var document = TaggedTestDocument.Open(TaggedSamples.LinksAndForms());
            var page = PdfDocumentPages.GetPage(document, 0);
            var annotations = page.Dictionary.GetArray(KnownName.Annots)!;
            var resolver = new TaggedObjectResolver(document, page);
            var first = reverse ? 1 : 0;
            foreach (var index in new[] { first, 1 - first, first })
            {
                var id = annotations.GetRaw(index).AsReference();
                var node = new PdfSemanticNode(PdfSemanticRole.Unknown, PdfNodeOrigin.Tagged, 0);
                resolver.Attach(node, new(PdfStructureKidKind.Object, null, 0, -1, id, default));
                if (node.AnnotationId != id || node.Bounds.IsEmpty || (index == 0 ? node.LinkUri != TaggedSamples.LinkUri : node.FieldLabel != TaggedSamples.FieldLabel))
                {
                    return false;
                }
            }

            return true;
        });
}
