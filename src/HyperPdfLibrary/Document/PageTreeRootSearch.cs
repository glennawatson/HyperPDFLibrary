// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Document;

/// <summary>
/// Finds the root of the page tree when the catalog names none, so the reader shows and the writer saves the same pages: a
/// <c>/Type /Pages</c> node with /Kids and no /Parent, or else the topmost ancestor with /Kids that the pages lead up to.
/// A node without /Kids lists no pages, and the reader would take it for a page, so it is never the root. The catalog is never
/// the root either, even when damage gives it /Kids, because a save writes it as the catalog.
/// </summary>
internal static class PageTreeRootSearch
{
    /// <summary>Finds the root of the page tree by searching the document's objects.</summary>
    /// <param name="store">The document's objects.</param>
    /// <returns>The root's object number, or 0 when there is none.</returns>
    internal static int Find(PdfObjectStore store)
    {
        var root = store.Trailer.GetRaw(KnownName.Root);
        var catalog = root.IsReference ? root.AsReference().Number : 0;
        var found = FindParentlessNode(store, catalog);
        return found > 0 ? found : FindAncestorOfPage(store, catalog);
    }

    /// <summary>Finds a <c>/Type /Pages</c> node with /Kids and no /Parent.</summary>
    /// <param name="store">The document's objects.</param>
    /// <param name="catalog">The catalog's object number, which is skipped.</param>
    /// <returns>The node's object number, or 0.</returns>
    private static int FindParentlessNode(PdfObjectStore store, int catalog)
    {
        for (var number = 1; number < store.Size; number++)
        {
            PdfOpenContext.ThrowIfCancelled(store.Context);
            if (number != catalog
                && StoreReading.GetObject(store, new(number, 0)).AsDictionary() is { } node
                && node.IsName(KnownName.Type, KnownName.Pages)
                && !node.ContainsKey(KnownName.Parent)
                && node.GetArray(KnownName.Kids) is not null)
            {
                return number;
            }
        }

        return 0;
    }

    /// <summary>Finds the topmost ancestor of the first page that leads up to one, for a root whose /Type was damaged.</summary>
    /// <param name="store">The document's objects.</param>
    /// <param name="catalog">The catalog's object number, which is never an ancestor.</param>
    /// <returns>The ancestor's object number, or 0.</returns>
    private static int FindAncestorOfPage(PdfObjectStore store, int catalog)
    {
        for (var number = 1; number < store.Size; number++)
        {
            PdfOpenContext.ThrowIfCancelled(store.Context);
            if (StoreReading.GetObject(store, new(number, 0)).AsDictionary() is { } page
                && page.IsName(KnownName.Type, KnownName.Page)
                && TopmostAncestor(store, page, catalog) is var top and > 0)
            {
                return top;
            }
        }

        return 0;
    }

    /// <summary>Follows a page's /Parent references to the top.</summary>
    /// <param name="store">The document's objects.</param>
    /// <param name="page">The page dictionary.</param>
    /// <param name="catalog">The catalog's object number, where the climb stops.</param>
    /// <returns>The object number of the topmost ancestor, or 0 when there is none or it has no /Kids.</returns>
    private static int TopmostAncestor(PdfObjectStore store, PdfDictionary page, int catalog)
    {
        var top = 0;
        var current = page;
        for (var depth = 0; depth < PdfLimits.MaxPageTreeDepth; depth++)
        {
            var parent = current.GetRaw(KnownName.Parent);
            if (!parent.IsReference || parent.AsReference().Number == catalog || StoreReading.Resolve(store, parent).AsDictionary() is not { } next)
            {
                break;
            }

            top = parent.AsReference().Number;
            current = next;
        }

        return top > 0 && current.GetArray(KnownName.Kids) is not null ? top : 0;
    }
}
