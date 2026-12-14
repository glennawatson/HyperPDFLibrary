// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Document;

/// <summary>
/// Flattens the page tree into an array of pages, depth first in document order, carrying inherited attributes down.
/// Loops and over-deep trees are cut off; when the tree yields no pages, the file is scanned for page objects instead.
/// </summary>
internal static class PageTreeReader
{
    /// <summary>Reads every page.</summary>
    /// <param name="objects">The document's objects.</param>
    /// <returns>The pages.</returns>
    internal static PdfPageSet Read(PdfObjectStore objects)
    {
        var root = objects.Catalog.GetRaw(KnownName.Pages);
        if (!NamesPageTree(objects, root) && PageTreeRootSearch.Find(objects) is var found and > 0)
        {
            // A catalog that names no page tree is given the root a save names in it, so the pages shown are the pages saved.
            PdfOpenContext.Report(objects.Context, PdfDiagnosticCode.PageTreeRebuilt, "The catalog did not name the page tree; the one found was used.", found, -1);
            root = PdfValue.FromReference(new(found, 0));
        }

        // The root's /Count is the page total in a well-formed tree; it only sizes the result array, so a wrong one costs one resize.
        var expected = StoreReading.Resolve(objects, root).AsDictionary()?.GetInt32(KnownName.Count, 0) ?? 0;
        var pages = new PdfPageBuffer(Math.Clamp(expected, 0, objects.Size));
        var walk = default(PageTreeWalk);
        try
        {
            walk = new(objects.Size) { CatalogNumber = CatalogNumber(objects) };
            var node = new PendingNode(root, default, 0, 0);
            var walking = true;
            while (walking)
            {
                PdfOpenContext.ThrowIfCancelled(objects.Context);
                if (Visit(objects, node, ref walk, ref pages, out var firstChild))
                {
                    node = firstChild;
                }
                else
                {
                    walking = TryNextChild(ref walk, out node);
                }
            }

            if (pages.Count > 0)
            {
                return pages.ToSet(objects);
            }
        }
        finally
        {
            walk.Release();
            pages.Dispose();
        }

        return ScanForPages(objects);
    }

    /// <summary>Gets the object number the trailer names as the catalog.</summary>
    /// <param name="objects">The document's objects.</param>
    /// <returns>The number, or 0 when the catalog is written in the trailer.</returns>
    private static int CatalogNumber(PdfObjectStore objects)
    {
        var root = objects.Trailer.GetRaw(KnownName.Root);
        return root.IsReference ? root.AsReference().Number : 0;
    }

    /// <summary>
    /// Determines whether the catalog's /Pages can be a page tree: a reference to a dictionary, or a node written in place with
    /// kids. Saving chooses the tree by the same rule, so the pages shown are the pages saved.
    /// </summary>
    /// <param name="objects">The document's objects.</param>
    /// <param name="pages">The catalog's /Pages.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    private static bool NamesPageTree(PdfObjectStore objects, PdfValue pages) =>
        pages.IsReference
            ? StoreReading.Resolve(objects, pages).AsDictionary() is not null
            : pages.AsDictionary() is { } inline && inline.GetArray(KnownName.Kids) is not null && !inline.IsName(KnownName.Type, KnownName.Page);

    /// <summary>Visits one node: adds a page, or enters its first kid.</summary>
    /// <param name="objects">The document's objects.</param>
    /// <param name="node">The node.</param>
    /// <param name="walk">The active ancestors and the object numbers already visited.</param>
    /// <param name="pages">The pages found.</param>
    /// <param name="firstChild">The first kid to visit, when the node has kids.</param>
    /// <returns>Whether the node has a first kid.</returns>
    private static bool Visit(PdfObjectStore objects, in PendingNode node, ref PageTreeWalk walk, ref PdfPageBuffer pages, out PendingNode firstChild)
    {
        firstChild = default;
        var id = node.Reference.AsReference();
        if (IsPlainPage(objects, id, walk.CatalogNumber))
        {
            // A plain page is recognised from its bytes and parsed when it is first used.
            pages.Add(new(id, null, node.InheritIndex));
            return false;
        }

        var dictionary = StoreReading.Resolve(objects, node.Reference).AsDictionary();
        if (dictionary is null)
        {
            return false;
        }

        var kids = dictionary.GetArray(KnownName.Kids);
        var saysPage = SaysPage(dictionary, id, walk.CatalogNumber);

        // A kid must be an indirect reference, so a direct dictionary with no kids of its own is only taken as a page when it says
        // it is one. Damage that cuts /Kids short swallows what follows, such as the trailer, as direct dictionaries that are not pages.
        if (kids is null && !id.IsValid && !saysPage)
        {
            return false;
        }

        if (kids is null || saysPage)
        {
            // The page itself is made when it is first used; what reading it would report is reported now.
            PdfPage.ReportFaults(dictionary, id);
            pages.Add(new(id, id.IsValid ? null : dictionary, node.InheritIndex));
            return false;
        }

        return Enter(objects, node, dictionary, kids, ref walk, ref pages, out firstChild);
    }

    /// <summary>Determines whether a kid is an object whose bytes show it to be a page, which the catalog never is.</summary>
    /// <param name="objects">The document's objects.</param>
    /// <param name="id">The kid's object, invalid for one written in place.</param>
    /// <param name="catalogNumber">The catalog's object number, or 0.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    private static bool IsPlainPage(PdfObjectStore objects, PdfObjectId id, int catalogNumber) =>
        id.IsValid && id.Number != catalogNumber && PageLeafProbe.TryRead(objects, id);

    /// <summary>
    /// Determines whether a node's /Type says it is a page. Saving writes the catalog as the catalog, so what a damaged one
    /// says of its type is not believed, and its /Kids alone says what it is in the tree.
    /// </summary>
    /// <param name="dictionary">The node.</param>
    /// <param name="id">Its object, invalid for one written in place.</param>
    /// <param name="catalogNumber">The catalog's object number, or 0.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool SaysPage(PdfDictionary dictionary, PdfObjectId id, int catalogNumber) =>
        (!id.IsValid || id.Number != catalogNumber) && dictionary.IsName(KnownName.Type, KnownName.Page);

    /// <summary>Enters an intermediate node: checks it is not too deep or a repeat, and moves to its first kid.</summary>
    /// <param name="objects">The document's objects.</param>
    /// <param name="node">The node.</param>
    /// <param name="dictionary">The node's dictionary.</param>
    /// <param name="kids">The node's kids.</param>
    /// <param name="walk">The active ancestors and the object numbers already visited.</param>
    /// <param name="pages">The pages found.</param>
    /// <param name="firstChild">The first kid to visit, when the node has kids.</param>
    /// <returns>Whether the node has a first kid.</returns>
    private static bool Enter(PdfObjectStore objects, in PendingNode node, PdfDictionary dictionary, PdfArray kids, ref PageTreeWalk walk, ref PdfPageBuffer pages, out PendingNode firstChild)
    {
        firstChild = default;
        var id = node.Reference.AsReference();

        // A page listed twice is listed twice, because each leaf is a page of the document; only intermediate nodes are guarded against loops.
        if (node.Depth >= PdfLimits.MaxPageTreeDepth)
        {
            PdfOpenContext.Report(objects.Context, PdfDiagnosticCode.RecursionLimit, "The page tree was too deep and was cut off.", id.Number, -1);
            return false;
        }

        if (id.IsValid && !walk.TryMarkVisited(id.Number))
        {
            PdfOpenContext.Report(objects.Context, PdfDiagnosticCode.RecursionLimit, "The page tree loops back on itself; the repeat was ignored.", id.Number, -1);
            return false;
        }

        var inherited = node.Inherited.With(dictionary);
        if (kids.Count == 0)
        {
            return false;
        }

        var depth = node.Depth + 1;
        var inheritIndex = pages.Intern(inherited, node.InheritIndex);
        if (kids.Count > 1)
        {
            walk.Push(new(kids, 1, kids.Count, inherited, inheritIndex, depth));
        }

        firstChild = new(kids.GetRaw(0), inherited, inheritIndex, depth);
        return true;
    }

    /// <summary>Advances to the next kid of the nearest ancestor that has one.</summary>
    /// <param name="walk">The active ancestors.</param>
    /// <param name="child">The next kid, when present.</param>
    /// <returns>Whether another kid remains.</returns>
    private static bool TryNextChild(ref PageTreeWalk walk, out PendingNode child)
    {
        while (walk.TryPop(out var ancestor))
        {
            if (ancestor.NextChildIndex >= ancestor.ChildCount)
            {
                continue;
            }

            child = new(ancestor.Kids.GetRaw(ancestor.NextChildIndex), ancestor.Inherited, ancestor.InheritIndex, ancestor.Depth);
            if (ancestor.NextChildIndex + 1 < ancestor.ChildCount)
            {
                walk.Push(ancestor with { NextChildIndex = ancestor.NextChildIndex + 1 });
            }

            return true;
        }

        child = default;
        return false;
    }

    /// <summary>Finds page objects by scanning every object, for files whose page tree is broken.</summary>
    /// <param name="objects">The document's objects.</param>
    /// <returns>The pages, in object order.</returns>
    private static PdfPageSet ScanForPages(PdfObjectStore objects)
    {
        var pages = new PdfPageBuffer(0);
        try
        {
            var previous = 0;
            var catalog = CatalogNumber(objects);
            for (var number = 1; number < objects.Size; number++)
            {
                PdfOpenContext.ThrowIfCancelled(objects.Context);
                var id = new PdfObjectId(number, 0);
                if (number == catalog || StoreReading.GetObject(objects, id).AsDictionary() is not { } dictionary || !dictionary.IsName(KnownName.Type, KnownName.Page))
                {
                    continue;
                }

                previous = pages.Intern(InheritFromParents(dictionary), previous);
                PdfPage.ReportFaults(dictionary, id);
                pages.Add(new(id, null, previous));
            }

            if (pages.Count > 0)
            {
                PdfOpenContext.Report(objects.Context, PdfDiagnosticCode.PageTreeRebuilt, "The page tree was missing or broken; the pages were found by scanning.", 0, -1);
            }

            return pages.ToSet(objects);
        }
        finally
        {
            pages.Dispose();
        }
    }

    /// <summary>Collects the attributes a page inherits by walking its /Parent chain; loops and over-deep chains are cut off.</summary>
    /// <param name="page">The page dictionary.</param>
    /// <returns>The inherited attributes.</returns>
    private static InheritedAttributes InheritFromParents(PdfDictionary page)
    {
        var parent = page.GetDictionary(KnownName.Parent);
        if (parent is null)
        {
            return default;
        }

        var chain = new List<PdfDictionary>();
        var visited = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance) { page, };
        while (parent is not null && chain.Count < PdfLimits.MaxPageTreeDepth && visited.Add(parent))
        {
            chain.Add(parent);
            parent = parent.GetDictionary(KnownName.Parent);
        }

        // The nearest ancestor is applied last, so it wins.
        var inherited = default(InheritedAttributes);
        for (var i = chain.Count - 1; i >= 0; i--)
        {
            inherited = inherited.With(chain[i]);
        }

        return inherited;
    }

    /// <summary>A page tree node waiting to be visited.</summary>
    /// <param name="Reference">The node, usually a reference.</param>
    /// <param name="Inherited">The attributes it inherits.</param>
    /// <param name="InheritIndex">The position of those attributes in the page set's table.</param>
    /// <param name="Depth">Its depth in the tree.</param>
    private readonly record struct PendingNode(PdfValue Reference, InheritedAttributes Inherited, int InheritIndex, int Depth);
}
