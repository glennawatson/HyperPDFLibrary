// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Objects;
using HyperPdfLibrary.Writing;

namespace HyperPdfLibrary.Creation;

/// <summary>Writes a document part hierarchy (<c>/DPartRoot</c>, ISO 32000-2 14.12) and points each page at its leaf part.</summary>
internal static class DocumentPartTreeWriter
{
    /// <summary>Writes the hierarchy.</summary>
    /// <param name="builder">The document, whose pages are all added.</param>
    /// <param name="tree">The hierarchy.</param>
    /// <exception cref="ArgumentException">The hierarchy does not fit the document's pages.</exception>
    internal static void Write(PdfDocumentBuilder builder, PdfDocumentPartTree tree)
    {
        tree.Validate(builder.PageCount);
        var names = builder.Names;
        var rootId = builder.Reserve();
        var nodeId = WriteNode(builder, tree.Root, rootId);
        var root = new PdfDictionary(null);
        root.Set(KnownName.Type, PdfValue.FromName(names.Intern("DPartRoot")));
        root.Set(names.Intern("DPartRootNode"), PdfValue.FromReference(nodeId));
        root.Set(names.Intern("RecordLevel"), PdfValue.FromInteger(tree.RecordLevel));
        if (tree.LevelNames.Count > 0)
        {
            var list = new PdfArray(null, tree.LevelNames.Count);
            foreach (var name in tree.LevelNames)
            {
                list.Add(PdfValue.FromName(names.Intern(name)));
            }

            root.Set(names.Intern("NodeNameList"), PdfValue.FromArray(list));
        }

        builder.Set(rootId, PdfValue.FromDictionary(root));
        builder.CatalogEntries.Set(names.Intern("DPartRoot"), PdfValue.FromReference(rootId));
    }

    /// <summary>Writes one part and the parts under it.</summary>
    /// <param name="builder">The document.</param>
    /// <param name="item">The part.</param>
    /// <param name="parent">The parent part or root.</param>
    /// <returns>The part's object.</returns>
    private static PdfObjectId WriteNode(PdfDocumentBuilder builder, PdfDocumentPartItem item, PdfObjectId parent)
    {
        var names = builder.Names;
        var id = builder.Reserve();
        var node = new PdfDictionary(null);
        node.Set(KnownName.Type, PdfValue.FromName(names.Intern("DPart")));
        node.Set(KnownName.Parent, PdfValue.FromReference(parent));
        if (item.IsLeaf)
        {
            node.Set(names.Intern("Start"), PdfValue.FromReference(builder.GetPageId(item.FirstPage)));
            if (item.LastPage != item.FirstPage)
            {
                node.Set(names.Intern("End"), PdfValue.FromReference(builder.GetPageId(item.LastPage)));
            }

            for (var page = item.FirstPage; page <= item.LastPage; page++)
            {
                builder.GetPageDictionary(page)?.Set(names.Intern("DPart"), PdfValue.FromReference(id));
            }
        }
        else
        {
            var kids = new PdfArray(null, item.Children.Count);
            foreach (var child in item.Children)
            {
                kids.Add(PdfValue.FromReference(WriteNode(builder, child, id)));
            }

            // ISO 32000-2 Table 409: /DParts is an array of non-empty arrays of children.
            var groups = new PdfArray(null, 1);
            groups.Add(PdfValue.FromArray(kids));
            node.Set(names.Intern("DParts"), PdfValue.FromArray(groups));
        }

        if (item.Metadata.Count > 0)
        {
            var metadata = new PdfDictionary(null);
            foreach (var (key, value) in item.Metadata)
            {
                metadata.Set(names.Intern(key), PdfValue.FromString(PdfText.Encode(value)));
            }

            node.Set(names.Intern("DPM"), PdfValue.FromDictionary(metadata));
        }

        builder.Set(id, PdfValue.FromDictionary(node));
        return id;
    }
}
