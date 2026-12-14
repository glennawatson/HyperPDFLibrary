// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Filters;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Writing;

/// <summary>
/// Gives the writers conforming copies of the catalog, page tree nodes and pages they are about to write: the required
/// /Type entries, a /Kids array, a /Count that matches the pages below, a /Parent that names the node that lists the
/// page, and page boxes with their corners the right way round. The document's own objects are never changed. Each fix
/// is reported as <see cref="PdfDiagnosticCode.FixedOnSave"/> so a viewer can tell the user.
/// </summary>
[DebuggerDisplay("PdfSaveRepairs: {_nodes.Count} page tree nodes")]
internal record struct PdfSaveRepairs : IDisposable
{
    /// <summary>The largest temporary page-tree table kept between saves.</summary>
    private const int MaxKeptNodes = 4096;

    /// <summary>The page tree nodes and pages, by object number.</summary>
    private readonly Dictionary<int, TreeNode> _nodes;

    /// <summary>The lifetime owner of the temporary table.</summary>
    private readonly ScratchSlots<Dictionary<int, TreeNode>> _slots;

    /// <summary>The objects the fixes read.</summary>
    private readonly PdfObjectStore _store;

    /// <summary>The object number of the catalog, or 0.</summary>
    private readonly int _catalogNumber;

    /// <summary>The object number the catalog's /Pages must name when it named nothing usable; otherwise 0.</summary>
    private int _catalogPages;

    /// <summary>The pages found by scanning when the page tree led to none, in object order.</summary>
    private SortedSet<int>? _scannedPages;

    /// <summary>The object number of the page tree root when its kids were rebuilt from a scan; otherwise 0.</summary>
    private int _scannedRoot;

    /// <summary>The page tree root made as a new object, or <see langword="null"/>.</summary>
    private PdfDictionary? _madeRoot;

    /// <summary>The object number of the root made, or 0.</summary>
    private int _madeNumber;

    /// <summary>Initializes a new instance of the <see cref="PdfSaveRepairs"/> struct by walking the page tree once.</summary>
    /// <param name="store">The document's objects.</param>
    /// <param name="allowNewObject">Whether a page tree root may be made as a new object, which only a writer that numbers the whole file can place.</param>
    internal PdfSaveRepairs(PdfObjectStore store, bool allowNewObject)
    {
        _store = store;
        _slots = store.ScratchPools.Slots<Dictionary<int, TreeNode>>();
        _nodes = _slots.Take() ?? [];
        try
        {
            var root = store.Trailer.GetRaw(KnownName.Root);
            _catalogNumber = root.IsReference ? root.AsReference().Number : 0;
            var pages = store.Catalog.GetRaw(KnownName.Pages);
            if (!TryUseInlineRoot(pages, allowNewObject))
            {
                ReadPageTree(pages, allowNewObject);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Gets one more than the highest number an object to be written may have, the one the repairs made included.</summary>
    internal readonly int NumberLimit => _madeRoot is null ? _store.Size : _madeNumber + 1;

    /// <summary>Returns the temporary page-tree table without recycling repaired result objects.</summary>
    public void Dispose()
    {
        var nodes = _nodes;
        var keep = nodes.EnsureCapacity(0) <= MaxKeptNodes;
        nodes.Clear();
        if (keep)
        {
            _ = _slots.Offer(nodes);
        }
    }

    /// <summary>Gets the object the repairs made, when its number is asked for.</summary>
    /// <param name="number">The object number.</param>
    /// <param name="value">The object.</param>
    /// <returns><see langword="true"/> when the repairs made that object.</returns>
    internal bool TryGetNewObject(int number, out PdfValue value)
    {
        value = _madeRoot is not null && number == _madeNumber ? PdfValue.FromDictionary(_madeRoot) : default;
        return !value.IsNull;
    }

    /// <summary>Returns the conforming form of an object about to be written.</summary>
    /// <param name="number">The object number.</param>
    /// <param name="value">The object's value.</param>
    /// <returns>The value itself when it needs no fix; otherwise a fixed copy.</returns>
    internal PdfValue Fix(int number, PdfValue value)
    {
        value = InCatalogPlace(number, value);
        if (value.Kind == PdfKind.Stream && (number == _catalogNumber || _nodes.ContainsKey(number)))
        {
            value = WithoutData(value.RequireStream(), number);
        }

        if (value.Kind != PdfKind.Dictionary || value.AsDictionary() is not { } source)
        {
            return value;
        }

        PdfDictionary? copy = null;
        if (number == _catalogNumber)
        {
            SetName(source, ref copy, KnownName.Type, KnownName.Catalog, number);
            FixCatalogPages(source, ref copy, number);
            DeclareExtensions(source, ref copy, number);
        }

        if (_nodes.TryGetValue(number, out var node))
        {
            // Inherited attributes are copied in first, so the checks below see them.
            FixScanned(source, ref copy, number);
            FixNode(copy ?? source, ref copy, number, node);
        }

        return copy is null ? value : PdfValue.FromDictionary(copy);
    }

    /// <summary>Determines whether a dictionary's entry for an inheritable key is one that will be there once written.</summary>
    /// <param name="dictionary">The page or page tree node.</param>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> for a dictionary under /Resources, or any object under another key.</returns>
    private static bool Supplies(PdfDictionary dictionary, KnownName key) =>
        key == KnownName.Resources ? dictionary.GetDictionary(key) is not null : !dictionary.Get(key).IsNull;

    /// <summary>Finds an inheritable entry in a page's old ancestors.</summary>
    /// <param name="page">The page dictionary.</param>
    /// <param name="key">The key.</param>
    /// <returns>The nearest ancestor's value, or null.</returns>
    private static PdfValue InheritedValue(PdfDictionary page, KnownName key)
    {
        var parent = page.GetDictionary(KnownName.Parent);
        for (var depth = 0; parent is not null && depth < PdfLimits.MaxPageTreeDepth; depth++)
        {
            if (Supplies(parent, key))
            {
                return parent.GetRaw(key);
            }

            parent = parent.GetDictionary(KnownName.Parent);
        }

        return default;
    }

    /// <summary>Applies the fixes that belong to a page tree rebuilt from a scan: new kids for the root, inherited attributes copied into the pages.</summary>
    /// <param name="source">The object's dictionary.</param>
    /// <param name="copy">The copy, made when the first fix is needed.</param>
    /// <param name="number">The object number.</param>
    private void FixScanned(PdfDictionary source, ref PdfDictionary? copy, int number)
    {
        if (number == _scannedRoot)
        {
            Edit(source, ref copy, number, "The page tree listed no pages, so it was rebuilt from the pages found.").Set(KnownName.Kids, PdfValue.FromArray(ScannedKids()));
        }
        else if (_scannedPages?.Contains(number) == true)
        {
            FlattenInherited(source, ref copy, number);
        }
    }

    /// <summary>Puts the catalog where /Root points when that object is only another reference, which needs repair to open.</summary>
    /// <param name="number">The object number.</param>
    /// <param name="value">The object's value.</param>
    /// <returns>The catalog for a /Root that pointed elsewhere; otherwise the value given.</returns>
    private PdfValue InCatalogPlace(int number, PdfValue value)
    {
        if (number != _catalogNumber || !value.IsReference)
        {
            return value;
        }

        PdfOpenContext.Report(_store.Context, PdfDiagnosticCode.FixedOnSave, "/Root reached the catalog through another reference, so the catalog was written in its place.", number, -1);
        return StoreReading.Resolve(_store, value);
    }

    /// <summary>Makes a plain dictionary of a catalog, page tree node or page that was read as a stream, dropping the entries that only a stream has.</summary>
    /// <param name="stream">The object read as a stream.</param>
    /// <param name="number">The object number.</param>
    /// <returns>The object as a dictionary.</returns>
    private PdfValue WithoutData(PdfStream stream, int number)
    {
        var plain = stream.Dictionary.Clone();
        _ = plain.Remove(KnownName.Length);
        _ = plain.Remove(KnownName.Filter);
        _ = plain.Remove(KnownName.DecodeParms);
        PdfOpenContext.Report(_store.Context, PdfDiagnosticCode.FixedOnSave, "A catalog, page tree node or page had stream data, which it cannot have, so it was written without it.", number, -1);
        return PdfValue.FromDictionary(plain);
    }

    /// <summary>Points the catalog's /Pages at the page tree root found by scanning, when it named none.</summary>
    /// <param name="source">The catalog dictionary.</param>
    /// <param name="copy">The copy, made when the first fix is needed.</param>
    /// <param name="number">The catalog's object number.</param>
    private void FixCatalogPages(PdfDictionary source, ref PdfDictionary? copy, int number)
    {
        if (_catalogPages != 0)
        {
            Edit(source, ref copy, number, "The catalog did not name the page tree, so the one found was named.").Set(KnownName.Pages, PdfValue.FromReference(new(_catalogPages, 0)));
        }
    }

    /// <summary>Walks the page tree the catalog names, or the one found when it names none, rebuilding a tree that leads to no page.</summary>
    /// <param name="pages">The catalog's /Pages.</param>
    /// <param name="allowNewObject">Whether a new root may be made for a file with no page tree node.</param>
    private void ReadPageTree(PdfValue pages, bool allowNewObject)
    {
        var pagesNumber = pages.IsReference && StoreReading.Resolve(_store, pages).AsDictionary() is not null ? pages.AsReference().Number : PageTreeRootSearch.Find(_store);
        if (pagesNumber == 0)
        {
            _catalogPages = allowNewObject ? MakeRoot() : 0;
            return;
        }

        _catalogPages = pages.IsReference && pages.AsReference().Number == pagesNumber ? 0 : pagesNumber;
        if (Walk(pagesNumber, 0, 0, false) == 0)
        {
            RebuildFromScan(pagesNumber);
        }
    }

    /// <summary>
    /// Takes a page tree that a damaged catalog holds inside itself, as the reader does. A writer that numbers the whole file
    /// makes it an object of its own, which ISO 32000 requires; another leaves it where it is.
    /// </summary>
    /// <param name="pages">The catalog's /Pages.</param>
    /// <param name="allowNewObject">Whether a new object may be made.</param>
    /// <returns><see langword="true"/> when the inline tree was taken.</returns>
    private bool TryUseInlineRoot(PdfValue pages, bool allowNewObject)
    {
        if (pages.IsReference || pages.AsDictionary() is not { } inline || inline.IsName(KnownName.Type, KnownName.Page)
            || inline.GetArray(KnownName.Kids) is not { } kids)
        {
            return false;
        }

        // A writer that makes no object only needs a number that no node walked has.
        var root = allowNewObject ? UnreferencedNumber.FindPastEnd(_store) : _store.Size;
        var count = WalkKids(kids, root, 0, Supplies(inline, KnownName.Resources));
        if (count == 0 || !allowNewObject)
        {
            // The pages keep the parents they name. For a tree that leads to none, the reader scans for pages, and so does this.
            _nodes.Clear();
            _catalogPages = count == 0 && allowNewObject ? MakeRoot() : 0;
            return true;
        }

        _nodes[root] = new(false, 0, count);
        _madeNumber = root;
        _madeRoot = inline;
        _catalogPages = root;
        PdfOpenContext.Report(_store.Context, PdfDiagnosticCode.FixedOnSave, "The catalog held the page tree inside itself, so it was made an object of its own.", 0, -1);
        return true;
    }

    /// <summary>
    /// Makes a page tree of the pages found by scanning, for a file whose own page tree leads to none: they become the kids
    /// of the root node, and (in <see cref="Fix"/>) take on the attributes they inherited from their old parents.
    /// </summary>
    /// <param name="root">The object number of the page tree root.</param>
    private void RebuildFromScan(int root)
    {
        if (StoreReading.GetObject(_store, new(root, 0)).AsDictionary() is null)
        {
            return;
        }

        ScanPages(root);
        if (_scannedPages is not { Count: > 0 })
        {
            return;
        }

        _scannedRoot = root;
        _nodes[root] = new(false, 0, _scannedPages.Count);
    }

    /// <summary>Makes a page tree root as a new object over the pages found by scanning, for a file that has no page tree node at all.</summary>
    /// <returns>The new object's number, or 0 when the file has no pages.</returns>
    private int MakeRoot()
    {
        var root = UnreferencedNumber.FindPastEnd(_store);
        ScanPages(root);
        if (_scannedPages is not { Count: > 0 })
        {
            return 0;
        }

        var node = new PdfDictionary(_store);
        node.Add(KnownName.Type, PdfValue.FromName(KnownName.Pages));
        node.Add(KnownName.Kids, PdfValue.FromArray(ScannedKids()));
        node.Add(KnownName.Count, PdfValue.FromInteger(_scannedPages.Count));
        _madeNumber = root;
        _madeRoot = node;
        _nodes[root] = new(false, 0, _scannedPages.Count);
        PdfOpenContext.Report(_store.Context, PdfDiagnosticCode.FixedOnSave, "The file had no page tree, so one was made from the pages found.", 0, -1);
        return root;
    }

    /// <summary>Finds every page object in the file and gives it the root as its parent.</summary>
    /// <param name="root">The object number of the page tree root, which is not a page.</param>
    private void ScanPages(int root)
    {
        for (var number = 1; number < _store.Size; number++)
        {
            AddScannedPage(number, root);
        }
    }

    /// <summary>Adds an object to the scanned pages when it is a page.</summary>
    /// <param name="number">The object number.</param>
    /// <param name="root">The object number of the page tree root.</param>
    private void AddScannedPage(int number, int root)
    {
        // The catalog is never one of the pages, whatever it says its type is.
        if (number == root || number == _catalogNumber || StoreReading.GetObject(_store, new(number, 0)).AsDictionary() is not { } page || !page.IsName(KnownName.Type, KnownName.Page))
        {
            return;
        }

        _ = (_scannedPages ??= []).Add(number);
        _nodes[number] = new(true, root, 1);
    }

    /// <summary>Makes the /Kids of a rebuilt root: one reference for each page found.</summary>
    /// <returns>The array.</returns>
    private PdfArray ScannedKids()
    {
        var pages = Required.Value(_scannedPages);
        var kids = new PdfArray(_store, pages.Count);
        foreach (var number in pages)
        {
            kids.Add(PdfValue.FromReference(new(number, 0)));
        }

        return kids;
    }

    /// <summary>Copies the resources, boxes and rotation a page inherited from its old parents into the page, now that its parent is the new root.</summary>
    /// <param name="source">The page dictionary.</param>
    /// <param name="copy">The copy, made when the first fix is needed.</param>
    /// <param name="number">The page's object number.</param>
    private void FlattenInherited(PdfDictionary source, ref PdfDictionary? copy, int number)
    {
        ReadOnlySpan<KnownName> keys = [KnownName.Resources, KnownName.MediaBox, KnownName.CropBox, KnownName.Rotate];
        foreach (var key in keys)
        {
            if (!Supplies(source, key) && InheritedValue(source, key) is { IsNull: false } value)
            {
                Edit(source, ref copy, number, "A page's inherited attributes were copied into it when the page tree was rebuilt.").Set(key, value);
            }
        }
    }

    /// <summary>Walks a node and the nodes below it.</summary>
    /// <param name="number">The node's object number.</param>
    /// <param name="parent">The number of the node that lists it, or 0.</param>
    /// <param name="depth">The depth.</param>
    /// <param name="inlineResources">Whether a node written inline above this one holds /Resources.</param>
    /// <returns>The pages in and below the node, counting a page as one.</returns>
    private int Walk(int number, int parent, int depth, bool inlineResources)
    {
        if (depth > PdfLimits.MaxPageTreeDepth || _nodes.ContainsKey(number) || StoreReading.GetObject(_store, new(number, 0)).AsDictionary() is not { } node)
        {
            return 0;
        }

        // The catalog's /Type is rewritten by the save, so its /Kids alone says what it is in the tree.
        if (node.GetArray(KnownName.Kids) is not { } kids || (number != _catalogNumber && node.IsName(KnownName.Type, KnownName.Page)))
        {
            _nodes[number] = new(true, parent, 1) { InlineResources = inlineResources };
            return 1;
        }

        // Added first, so a loop back to this node stops here.
        _nodes[number] = new(false, parent, 0) { InlineResources = inlineResources };
        var pages = WalkKids(kids, number, depth, false);
        _nodes[number] = new(false, parent, pages) { InlineResources = inlineResources };
        return pages;
    }

    /// <summary>
    /// Walks the kids of a node as the reader does, so that a node or page a damaged file wrote inside /Kids counts like one
    /// with its own number, and the tree is not mistaken for one that leads to no page.
    /// </summary>
    /// <param name="kids">The kids.</param>
    /// <param name="number">The number of the object that holds them.</param>
    /// <param name="depth">The depth of the node that lists them.</param>
    /// <param name="inlineResources">Whether a node written inline between the kids and that object holds /Resources.</param>
    /// <returns>The pages in and below the kids.</returns>
    private int WalkKids(PdfArray kids, int number, int depth, bool inlineResources)
    {
        var pages = 0;
        for (var i = 0; i < kids.Count; i++)
        {
            var kid = kids.GetRaw(i);
            pages += kid.IsReference
                ? Walk(kid.AsReference().Number, number, depth + 1, inlineResources)
                : WalkInline(kid.AsDictionary(), number, depth + 1, inlineResources);
        }

        return pages;
    }

    /// <summary>Walks a node or page written inside a /Kids array.</summary>
    /// <param name="node">The dictionary, or <see langword="null"/> when the entry is something else.</param>
    /// <param name="number">The number of the object that holds it.</param>
    /// <param name="depth">Its depth.</param>
    /// <param name="inlineResources">Whether a node written inline above it holds /Resources.</param>
    /// <returns>The pages in and below it.</returns>
    private int WalkInline(PdfDictionary? node, int number, int depth, bool inlineResources)
    {
        if (node is null || depth > PdfLimits.MaxPageTreeDepth)
        {
            return 0;
        }

        // The reader takes an inline dictionary with no kids as a page only when it says it is one.
        var isPage = node.IsName(KnownName.Type, KnownName.Page);
        if (node.GetArray(KnownName.Kids) is not { } kids || isPage)
        {
            return isPage ? 1 : 0;
        }

        return WalkKids(kids, number, depth, inlineResources || Supplies(node, KnownName.Resources));
    }

    /// <summary>Fixes a page tree node or a page.</summary>
    /// <param name="source">The object's dictionary.</param>
    /// <param name="copy">The copy, made when the first fix is needed.</param>
    /// <param name="number">The object number.</param>
    /// <param name="node">What the walk found about the object.</param>
    private void FixNode(PdfDictionary source, ref PdfDictionary? copy, int number, in TreeNode node)
    {
        // A damaged file may also use its catalog as a page or page tree node; it stays typed as the catalog, so that one save
        // does not change on the next.
        if (number != _catalogNumber)
        {
            SetName(source, ref copy, KnownName.Type, node.IsPage ? KnownName.Page : KnownName.Pages, number);
        }

        FixParent(source, ref copy, number, node.Parent);
        FixBox(source, ref copy, KnownName.MediaBox, number);
        FixBox(source, ref copy, KnownName.CropBox, number);
        FixResources(source, ref copy, number, node);
        if (node.IsPage)
        {
            return;
        }

        if (source.GetInt32(KnownName.Count, -1) != node.Pages)
        {
            Edit(source, ref copy, number, "A page tree node's /Count was wrong.").Set(KnownName.Count, PdfValue.FromInteger(node.Pages));
        }
    }

    /// <summary>
    /// Removes a /Resources that is no dictionary, and gives a page left with none, own or inherited, an empty one, because
    /// ISO 32000 requires the entry.
    /// </summary>
    /// <param name="source">The object's dictionary.</param>
    /// <param name="copy">The copy, made when the first fix is needed.</param>
    /// <param name="number">The object number.</param>
    /// <param name="node">What the walk found about the object.</param>
    private void FixResources(PdfDictionary source, ref PdfDictionary? copy, int number, in TreeNode node)
    {
        // A reference to a missing object is dropped by the writer, so it counts as no entry already.
        if (Supplies(source, KnownName.Resources))
        {
            return;
        }

        // A page's /Parent is set to the node that lists it, so only that node and its ancestors supply resources. What a page
        // rebuilt from a scan inherited from its old parents was copied into it already.
        if (node.IsPage && !node.InlineResources && !TreeHasResources(node.Parent))
        {
            Edit(source, ref copy, number, "A page had no /Resources, which a page needs, so an empty one was added.").Set(KnownName.Resources, PdfValue.FromDictionary(new(_store)));
            return;
        }

        if (!source.GetRaw(KnownName.Resources).IsNull)
        {
            _ = Edit(source, ref copy, number, "A /Resources that was no dictionary was removed.").Remove(KnownName.Resources);
        }
    }

    /// <summary>Determines whether a page tree node, or one of its ancestors in the tree, holds /Resources for the pages below.</summary>
    /// <param name="node">The object number of the first node to look at.</param>
    /// <returns><see langword="true"/> when one does.</returns>
    private bool TreeHasResources(int node)
    {
        for (var depth = 0; node != 0 && depth < PdfLimits.MaxPageTreeDepth; depth++)
        {
            if (_nodes[node].InlineResources
                || (StoreReading.GetObject(_store, new(node, 0)).AsDictionary() is { } dictionary && Supplies(dictionary, KnownName.Resources)))
            {
                return true;
            }

            // Every parent was walked before the entries it lists, so it has an entry.
            node = _nodes[node].Parent;
        }

        return false;
    }

    /// <summary>Sets /Parent to the node that lists the object, and removes it from the root.</summary>
    /// <param name="source">The object's dictionary.</param>
    /// <param name="copy">The copy, made when the first fix is needed.</param>
    /// <param name="number">The object number.</param>
    /// <param name="parent">The number of the node that lists the object, or 0 for the root.</param>
    private void FixParent(PdfDictionary source, ref PdfDictionary? copy, int number, int parent)
    {
        var current = source.GetRaw(KnownName.Parent);
        if (parent == 0)
        {
            if (!current.IsNull)
            {
                _ = Edit(source, ref copy, number, "The root of the page tree had a /Parent.").Remove(KnownName.Parent);
            }

            return;
        }

        if (!current.IsReference || current.AsReference().Number != parent)
        {
            Edit(source, ref copy, number, "A page tree entry's /Parent was missing or wrong.").Set(KnownName.Parent, PdfValue.FromReference(new(parent, 0)));
        }
    }

    /// <summary>Swaps the corners of a box that has them the wrong way round, and replaces or removes an unusable one.</summary>
    /// <param name="source">The page dictionary.</param>
    /// <param name="copy">The copy, made when the first fix is needed.</param>
    /// <param name="key">The box key.</param>
    /// <param name="number">The page's object number.</param>
    private void FixBox(PdfDictionary source, ref PdfDictionary? copy, KnownName key, int number)
    {
        // A box is corrected only when its corners are swapped.
        if (PageBoxes.Corrected(source, key) is { } corrected)
        {
            Edit(source, ref copy, number, "A page box had its corners the wrong way round.").Set(key, PdfValue.FromArray(corrected));
        }
        else if (PageBoxes.Inspect(source, key) == PageBoxes.BoxState.Unusable)
        {
            ReplaceUnusable(source, ref copy, key, number);
        }
    }

    /// <summary>Replaces an unusable /MediaBox with US Letter, as readers do, and removes any other unusable box.</summary>
    /// <param name="source">The page dictionary.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="key">The box key.</param>
    /// <param name="number">The page's object number.</param>
    private void ReplaceUnusable(PdfDictionary source, ref PdfDictionary? copy, KnownName key, int number)
    {
        var edited = Edit(source, ref copy, number, "A page box was empty or not four numbers.");
        if (key == KnownName.MediaBox)
        {
            edited.Set(key, PdfValue.FromArray(PdfPage.DefaultMediaBox.ToArray(_store)));
            return;
        }

        _ = edited.Remove(key);
    }

    /// <summary>Sets a name entry that is missing or different.</summary>
    /// <param name="source">The object's dictionary.</param>
    /// <param name="copy">The copy, made when the first fix is needed.</param>
    /// <param name="key">The key.</param>
    /// <param name="name">The name it must have.</param>
    /// <param name="number">The object number.</param>
    private void SetName(PdfDictionary source, ref PdfDictionary? copy, KnownName key, KnownName name, int number)
    {
        if (!source.IsName(key, name))
        {
            Edit(source, ref copy, number, "A required /Type entry was missing or wrong.").Set(key, PdfValue.FromName(name));
        }
    }

    /// <summary>Gets the copy to change, making it and reporting the fix the first time.</summary>
    /// <param name="source">The object's dictionary.</param>
    /// <param name="copy">The copy, made here when null.</param>
    /// <param name="number">The object number.</param>
    /// <param name="message">What was fixed.</param>
    /// <returns>The copy.</returns>
    private PdfDictionary Edit(PdfDictionary source, ref PdfDictionary? copy, int number, string message)
    {
        PdfOpenContext.Report(_store.Context, PdfDiagnosticCode.FixedOnSave, message, number, -1);
        return copy ??= source.Clone();
    }

    /// <summary>
    /// Adds the ISO/TS 32003 extension to the catalog of an AES-GCM document that does not declare it, and the ISO/TS 32004
    /// extension to the catalog of a document that needs a PDF MAC and does not declare it.
    /// </summary>
    /// <param name="source">The catalog.</param>
    /// <param name="copy">The copy, made when the first fix is needed.</param>
    /// <param name="number">The object number.</param>
    private void DeclareExtensions(PdfDictionary source, ref PdfDictionary? copy, int number)
    {
        var current = copy ?? source;
        if (AesGcmExtension.IsRequired(_store) && !AesGcmExtension.IsDeclared(current, _store.Names))
        {
            PdfOpenContext.Report(_store.Context, PdfDiagnosticCode.FixedOnSave, "The catalog did not declare the AES-GCM extension (ISO/TS 32003), so it was added.", number, -1);
            copy = AesGcmExtension.Declare(current, _store);
            current = copy;
        }

        if (!PdfMacExtension.IsRequired(_store) || PdfMacExtension.IsDeclared(current, _store.Names))
        {
            return;
        }

        PdfOpenContext.Report(_store.Context, PdfDiagnosticCode.FixedOnSave, "The catalog did not declare the PDF MAC extension (ISO/TS 32004), so it was added.", number, -1);
        copy = PdfMacExtension.Declare(current, _store);
    }

    /// <summary>What the walk found about a page tree node or page.</summary>
    /// <param name="IsPage">Whether the object is a page.</param>
    /// <param name="Parent">The number of the node that lists it, or 0 for the root.</param>
    /// <param name="Pages">The pages in and below it.</param>
    private readonly record struct TreeNode(bool IsPage, int Parent, int Pages)
    {
        /// <summary>Gets a value indicating whether a node written inline above this one holds /Resources.</summary>
        public bool InlineResources { get; init; }
    }
}
