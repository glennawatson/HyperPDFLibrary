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

/// <summary>Checks the forward and reverse indexes of tagged documents on generated element and marked-content lookups.</summary>
public sealed class PdfStructureTreeFuzzTests
{
    /// <summary>The indexed root element.</summary>
    private const string RootElement = "4 0 R";

    /// <summary>Gets tagged pages with tables, links, fields, namespaces and named or nested page content.</summary>
    private static Gen<byte[]> Documents { get; } = Gen.OneOf(TaggedSamples.Basic, TaggedSamples.TableAndList, TaggedSamples.Namespaces, TaggedSamples.LinksAndForms, TaggedSamples.NamedAndFormContent)
        .Select(static build => build());

    /// <summary>Catalog language and page references reach nested elements, while descriptions remain local to their owner.</summary>
    [Test]
    public void NestedElementsRetainTheirSourceAndInheritedProperties() =>
        Gen.Select(Gen.Bool, Gen.OneOf("de", "en", "fr"), Gen.Byte, Gen.OneOf("dog", "cat")).Sample(static (marked, language, mcid, label) =>
        {
            using var doc = StructureDocuments.Open(
                $"/StructTreeRoot << /K 4 0 R >> /Lang ({language}) /MarkInfo << /Marked {(marked ? "true" : "false")} >>",
                "<< /S /Document /Pg 3 0 R /K 5 0 R >>",
                $"<< /S /P /Alt ({label}) /ActualText ({label}) /E ({label}) /T ({label}) /K {mcid} >>");
            var tree = PdfStructureTree.Load(doc)!;
            var root = tree.Roots.Single();
            var child = root.Kids.Single().Element!;
            var content = child.Kids.Single();
            return tree.IsMarked == marked && tree.Language == language && ReferenceEquals(child.Parent, root) && child.Depth == 1 && child.PageIndex == 0
                && child.Type == PdfStructureType.Paragraph && child.Role == PdfSemanticRole.Paragraph && !child.ResolvesToMathMl && child.Namespace is null
                && child.AlternateText == label && child.ActualText == label && child.Expansion == label && child.Title == label && child.Language == language
                && child.Attributes.ColumnSpan == 1 && content.Kind == PdfStructureKidKind.MarkedContent && content.PageIndex == 0
                && content.Mcid == mcid && !content.Object.IsValid && !content.Stream.IsValid;
        });

    /// <summary>Changing a cell's span does not change its field description or checked state.</summary>
    [Test]
    public void FieldAttributesSurviveACellSpanChange() =>
        Gen.Select(Gen.Byte, Gen.OneOf("on", "off", "neutral"), Gen.OneOf("Subscribe", "Accept")).Sample(static (span, state, description) =>
        {
            var field = new PdfPrintFieldAttributes("cb", state, description);
            var original = new PdfStructureAttributes(string.Empty, null, PdfTableScope.None, [], 1, 1, string.Empty, string.Empty) { PrintField = field };
            var changed = original with { ColumnSpan = span + 1 };
            return changed.ColumnSpan == span + 1 && original.ColumnSpan == 1 && changed.PrintField.Checked == state && changed.PrintField.Description == description;
        });

    /// <summary>Parent records point to an indexed element by identity, not by matching the text of an unindexed direct dictionary.</summary>
    [Test]
    public void DirectParentEntriesCannotImpersonateIndexedElements() =>
        Gen.OneOf(RootElement, "<< /S /Span >>", "false", "null").Sample(static entry =>
        {
            using var doc = StructureDocuments.OpenPage($"/StructTreeRoot << /K 4 0 R /ParentTree << /Nums [0 [{entry}]] >> >>", "/StructParents 0", "<< /S /Span >>");
            var tree = PdfStructureTree.Load(doc)!;
            var expected = entry == RootElement ? tree.Roots[0] : null;
            return ReferenceEquals(tree.GetMarkedContentParent(0, 0), expected);
        });

    /// <summary>A role mapping names the custom tag and its target. The ID tree can use either string encoding for a name that the element does not carry.</summary>
    [Test]
    public void IdTreeAndRoleMapAreIndependentOfElementIds() =>
        Gen.Select(Gen.OneOf("Résumé", "日本語"), Gen.OneOf("H", "P", "Span"), Gen.Bool, Gen.Bool, Gen.Bool).Sample(static (key, target, utf8, reachable, declared) =>
        {
            var binary = utf8 ? PdfText.EncodeUtf8(key) : PdfText.Encode(key);
            using var doc = StructureDocuments.OpenPage(
                $"/StructTreeRoot << /K [null 4 0 R 4 0 R] /RoleMap << /PrivateTag /{target} >> /IDTree << /Names [<{Convert.ToHexString(binary)}> {(reachable ? RootElement : "5 0 R")}] >> >>",
                string.Empty,
                $"<< /S /PrivateTag {(declared ? "/ID (own)" : string.Empty)} >>",
                "<< /S /P >>");
            var tree = PdfStructureTree.Load(doc)!;
            var mapping = PdfDocumentStructureEditing.GetRoleMap(doc).Single();
            return tree.Roots is [var element] && mapping == new PdfRoleMapping(element.RawType, element.MappedType) && mapping.Type == "PrivateTag" && mapping.MapsTo == target
                && ReferenceEquals(tree.FindById(key), reachable ? element : null) && ReferenceEquals(tree.FindById("own"), declared ? element : null) && tree.FindById("other") is null;
        });

    /// <summary>Looking an element up by its dictionary or unique ID finds the element reached through its parent.</summary>
    [Test]
    public void TreeAndIndexLocateTheSameElements() =>
        Gen.Select(Documents, Gen.Byte, Gen.Int).Sample(static (bytes, offset, mcid) =>
        {
            using var document = TaggedTestDocument.Open(bytes);
            var tree = PdfStructureTree.Load(document)!;
            var queue = new Queue<PdfStructureElement>(tree.Roots);
            var elements = new List<PdfStructureElement>();
            while (queue.TryDequeue(out var element))
            {
                elements.Add(element);
                foreach (var kid in element.Kids)
                {
                    if (kid.Element is { } child)
                    {
                        queue.Enqueue(child);
                    }
                }
            }

            var picked = elements[offset % elements.Count];
            var parents = new List<PdfStructureElement?>();
            tree.GetPageParents(0, parents);
            var expectedParent = (uint)mcid < (uint)parents.Count ? parents[mcid] : null;
            return elements.Count == tree.ElementCount && ReferenceEquals(picked, tree.Find(picked.Dictionary))
                && (picked.ElementId is null || ReferenceEquals(picked, tree.FindById(picked.ElementId)))
                && ReferenceEquals(tree.GetMarkedContentParent(0, mcid), expectedParent)
                && tree.GetObjectParent(tree.Root) is null && tree.GetStructParents(-1) == -1;
        });
}
