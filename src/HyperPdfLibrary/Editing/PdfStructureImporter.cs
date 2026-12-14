// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Forms;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Editing;

/// <summary>
/// Copies the part of a tagged source document's structure tree that belongs to some pages into a tagged target, for
/// inserted pages. The structure elements that own the pages' marked content and annotations, and their ancestors, are
/// copied under the target's <c>/StructTreeRoot</c>; kids that belong to other pages are left out. Each page gets a new
/// <c>/StructParents</c> key, and new <c>/ParentTree</c> entries list the copied elements by marked content id, so the
/// content streams keep their MCIDs. Role map and class map entries the target lacks are added; the target's win.
/// </summary>
/// <remarks>Not thread-safe. Elements' <c>/ID</c> and <c>/Ref</c> entries are not copied.</remarks>
[DebuggerDisplay("PdfStructureImporter: {_elements.Count} elements")]
internal sealed class PdfStructureImporter
{
    /// <summary>The source elements being copied, by source object number, with their reserved target ids.</summary>
    private readonly Dictionary<int, PdfObjectId> _elements = [];

    /// <summary>The parent through which each copied element is reachable; zero denotes a top-level copy.</summary>
    private readonly Dictionary<int, int> _parents = [];

    /// <summary>The transaction receiving the copies.</summary>
    private readonly PdfEditTransaction _transaction;

    /// <summary>The store receiving the copies.</summary>
    private readonly PdfObjectStore _target;

    /// <summary>The store copied from.</summary>
    private readonly PdfObjectStore _source;

    /// <summary>The importer that copies everything but the structure elements.</summary>
    private readonly PdfStoreImporter _importer;

    /// <summary>The target page of each inserted source page, by source object number.</summary>
    private readonly Dictionary<int, PdfObjectId> _pages;

    /// <summary>The source <c>/StructTreeRoot</c>.</summary>
    private readonly PdfDictionary _sourceRoot;

    /// <summary>The target <c>/StructTreeRoot</c> object.</summary>
    private readonly PdfObjectId _targetRootId;

    /// <summary>Initializes a new instance of the <see cref="PdfStructureImporter"/> class.</summary>
    /// <param name="transaction">The transaction receiving the copies.</param>
    /// <param name="target">The store receiving the copies.</param>
    /// <param name="source">The store copied from.</param>
    /// <param name="importer">The importer that copies the other objects.</param>
    /// <param name="pages">The target page of each inserted source page, by source object number.</param>
    /// <param name="roots">The source root and the target root's id.</param>
    private PdfStructureImporter(PdfEditTransaction transaction, PdfObjectStore target, PdfObjectStore source, PdfStoreImporter importer, Dictionary<int, PdfObjectId> pages, StructureRoots roots)
    {
        _transaction = transaction;
        _target = target;
        _source = source;
        _importer = importer;
        _pages = pages;
        _sourceRoot = roots.SourceRoot;
        _targetRootId = roots.TargetRootId;
    }

    /// <summary>Gets the keys copied from a marked content or object reference besides /Type and /Pg.</summary>
    private static ReadOnlySpan<KnownName> ReferenceKeys => [KnownName.MCID, KnownName.Obj];

    /// <summary>Creates an importer when both documents are tagged.</summary>
    /// <param name="transaction">The transaction receiving the copies.</param>
    /// <param name="target">The store receiving the copies.</param>
    /// <param name="source">The store copied from.</param>
    /// <param name="importer">The importer that copies the other objects.</param>
    /// <param name="pages">The target page of each inserted source page, by source object number.</param>
    /// <returns>The importer, or <see langword="null"/> when either document has no structure tree the copy can use.</returns>
    internal static PdfStructureImporter? Create(PdfEditTransaction transaction, PdfObjectStore target, PdfObjectStore source, PdfStoreImporter importer, Dictionary<int, PdfObjectId> pages)
    {
        var sourceRoot = source.Catalog.GetDictionary(KnownName.StructTreeRoot);
        var targetRootId = target.Catalog.GetRaw(KnownName.StructTreeRoot).AsReference();
        return sourceRoot is not null && targetRootId.IsValid && StoreReading.GetDictionary(target, targetRootId) is not null
            ? new(transaction, target, source, importer, pages, new(sourceRoot, targetRootId))
            : null;
    }

    /// <summary>Copies the structure of some pages.</summary>
    /// <param name="sourcePages">The inserted source pages.</param>
    /// <returns>The new <c>/StructParents</c> key of each page, or -1 for a page with no structure.</returns>
    internal int[] Import(ReadOnlySpan<PdfPage> sourcePages)
    {
        var keys = new int[sourcePages.Length];
        Array.Fill(keys, -1);
        var owners = new List<OwnerList>();
        var annotations = new List<AnnotationOwner>();
        var sourceTree = _sourceRoot.GetDictionary(KnownName.ParentTree);
        for (var i = 0; i < sourcePages.Length; i++)
        {
            CollectOwners(sourceTree, sourcePages[i], i, owners, annotations);
        }

        if (owners.Count == 0 && annotations.Count == 0)
        {
            return keys;
        }

        var root = StoreReading.GetObject(_target, _targetRootId).RequireDictionary().Clone();
        var next = FormStructureTree.NextKey(root);
        var entries = new List<FormStructureTree.ParentEntry>(owners.Count + annotations.Count);
        MarkRelevant(owners, annotations);
        foreach (var (pageIndex, list) in owners)
        {
            keys[pageIndex] = next;
            entries.Add(new(next, PdfValue.FromArray(MapOwners(list))));
            next = checked(next + 1);
        }

        foreach (var annotation in annotations)
        {
            if (!_elements.TryGetValue(annotation.Owner.Number, out var copied))
            {
                continue;
            }

            _importer.SetStructParent(annotation.Number, next);
            entries.Add(new(next, PdfValue.FromReference(copied)));
            next = checked(next + 1);
        }

        if (entries.Count != 0)
        {
            if (_elements.Count != 0)
            {
                FormStructureTree.AppendKids(_transaction, _target, root, WriteElements(root));
            }

            root.Set(KnownName.ParentTree, FormStructureTree.AppendEntries(_transaction, _target, root.GetRaw(KnownName.ParentTree), entries));
            root.Set(KnownName.ParentTreeNextKey, PdfValue.FromInteger(next));
            _transaction.Replace(_targetRootId, PdfValue.FromDictionary(root));
        }

        return keys;
    }

    /// <summary>Reads the elements that own a page's marked content, and those that own its annotations.</summary>
    /// <param name="sourceTree">The source parent tree.</param>
    /// <param name="page">The source page.</param>
    /// <param name="index">The page's position in the inserted pages.</param>
    /// <param name="owners">Receives the page's list of owners by marked content id.</param>
    /// <param name="annotations">Receives the owners of the page's annotations.</param>
    private static void CollectOwners(PdfDictionary? sourceTree, PdfPage page, int index, List<OwnerList> owners, List<AnnotationOwner> annotations)
    {
        var key = page.Dictionary.GetInt32(KnownName.StructParents, -1);
        if (key >= 0 && NameTree.FindNumber(sourceTree, key).AsArray() is { } list)
        {
            owners.Add(new(index, list));
        }

        var annots = page.Dictionary.GetArray(KnownName.Annots);
        for (var i = 0; annots is not null && i < annots.Count; i++)
        {
            var number = annots.GetRaw(i).AsReference().Number;
            var annotationKey = annots.GetDictionary(i)?.GetInt32(KnownName.StructParent, -1) ?? -1;
            var owner = annotationKey >= 0 ? NameTree.FindNumberRaw(sourceTree, annotationKey) : default;
            if (owner.IsReference && number != 0)
            {
                annotations.Add(new(number, owner.AsReference()));
            }
        }
    }

    /// <summary>Determines whether an element entry is written by the importer itself or not copied.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> for /P, /K, /Pg, /ID and /Ref.</returns>
    private static bool IsStructural(PdfName key) => key.Is(KnownName.P) || key.Is(KnownName.K) || key.Is(KnownName.Pg) || key.Is(KnownName.ID) || key.Is(KnownName.Ref);

    /// <summary>Determines whether a kid dictionary is a marked content or object reference.</summary>
    /// <param name="kid">The kid.</param>
    /// <returns><see langword="true"/> for /MCR and /OBJR.</returns>
    private static bool IsReference(PdfDictionary kid) => kid.IsName(KnownName.Type, KnownName.MCR) || kid.IsName(KnownName.Type, KnownName.OBJR);

    /// <summary>Finds the source page an element belongs to: its <c>/Pg</c>, else the nearest ancestor's.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The page's source object number, or 0.</returns>
    private static int FindPageNumber(PdfDictionary element)
    {
        var node = element;
        for (var depth = 0; node is not null && depth < PdfLimits.MaxNesting; depth++)
        {
            var page = node.GetRaw(KnownName.Pg).AsReference();
            if (page.IsValid)
            {
                return page.Number;
            }

            node = node.GetDictionary(KnownName.P);
        }

        return 0;
    }

    /// <summary>Reserves a target object for every element that owns copied content and for each of its ancestors.</summary>
    /// <param name="owners">The owners of the pages' marked content.</param>
    /// <param name="annotations">The owners of the pages' annotations.</param>
    private void MarkRelevant(List<OwnerList> owners, List<AnnotationOwner> annotations)
    {
        foreach (var (_, list) in owners)
        {
            for (var i = 0; i < list.Count; i++)
            {
                MarkWithAncestors(list.GetRaw(i).AsReference());
            }
        }

        foreach (var annotation in annotations)
        {
            MarkWithAncestors(annotation.Owner);
        }
    }

    /// <summary>Reserves a target object for an element and its ancestors below the root.</summary>
    /// <param name="start">The element.</param>
    private void MarkWithAncestors(PdfObjectId start)
    {
        var id = start;
        for (var depth = 0; depth < PdfLimits.MaxNesting && id.IsValid && !_elements.ContainsKey(id.Number); depth++)
        {
            if (StoreReading.GetObject(_source, id).AsDictionary() is not { } element || ReferenceEquals(element, _sourceRoot))
            {
                return;
            }

            var reserved = _transaction.Add(default);
            _elements[id.Number] = reserved;
            _importer.MapObject(id, reserved);
            id = element.GetRaw(KnownName.P).AsReference();
        }
    }

    /// <summary>Converts a page's source owner list into target references, keeping each marked content id's position.</summary>
    /// <param name="list">The source list.</param>
    /// <returns>The list in the target; a null where an entry has no copied owner.</returns>
    private PdfArray MapOwners(PdfArray list)
    {
        var mapped = new PdfArray(_target, list.Count);
        for (var i = 0; i < list.Count; i++)
        {
            var id = list.GetRaw(i).AsReference();
            mapped.Add(id.IsValid && _elements.TryGetValue(id.Number, out var target) ? PdfValue.FromReference(target) : default);
        }

        return mapped;
    }

    /// <summary>Writes every reserved element and, when there are several top-level ones, a grouping element for them.</summary>
    /// <param name="root">The target root being rewritten.</param>
    /// <returns>The elements to add to the root's kids.</returns>
    private PdfValue[] WriteElements(PdfDictionary root)
    {
        var tops = FindTops();
        PdfObjectId parent;
        PdfValue[] result;
        if (tops.Count == 1)
        {
            parent = _targetRootId;
            result = [PdfValue.FromReference(_elements[tops[0]])];
        }
        else
        {
            parent = _transaction.Add(default);
            result = [PdfValue.FromReference(parent)];
            WriteGrouping(parent, tops);
        }

        foreach (var (number, id) in _elements)
        {
            var element = StoreReading.GetObject(_source, new(number, 0)).RequireDictionary();
            var parentId = _elements.GetValueOrDefault(_parents[number], parent);
            _transaction.Replace(id, PdfValue.FromDictionary(CopyElement(number, element, parentId)));
        }

        MergeMap(root, KnownName.RoleMap);
        MergeMap(root, KnownName.ClassMap);
        return result;
    }

    /// <summary>Writes the grouping element that holds several top-level copies.</summary>
    /// <param name="id">The grouping element's object.</param>
    /// <param name="tops">The source numbers of the top-level elements.</param>
    private void WriteGrouping(PdfObjectId id, List<int> tops)
    {
        var grouping = new PdfDictionary(_target);
        grouping.Set(KnownName.Type, PdfValue.FromName(KnownName.StructElem));
        grouping.Set(KnownName.S, PdfValue.FromName(_target.Names.Intern("Document")));
        grouping.Set(KnownName.P, PdfValue.FromReference(_targetRootId));
        var kids = new PdfArray(_target, tops.Count);
        foreach (var number in tops)
        {
            kids.Add(PdfValue.FromReference(_elements[number]));
        }

        grouping.Set(KnownName.K, PdfValue.FromArray(kids));
        _transaction.Replace(id, PdfValue.FromDictionary(grouping));
    }

    /// <summary>Finds the copied elements that sit directly under the source root, in document order.</summary>
    /// <returns>The source object numbers.</returns>
    private List<int> FindTops()
    {
        var tops = new List<int>();
        var pending = new Queue<int>();
        AddChildren(_sourceRoot, 0, pending);
        tops.AddRange(pending);
        VisitChildren(pending);

        // An owner omitted from its parent's kids still needs a path from the root.
        foreach (var number in _elements.Keys)
        {
            if (!_parents.TryAdd(number, 0))
            {
                continue;
            }

            tops.Add(number);
            pending.Enqueue(number);
            VisitChildren(pending);
        }

        return tops;
    }

    /// <summary>Assigns each reachable child a parent once, including when a source contains back references.</summary>
    /// <param name="pending">Elements whose children remain to be visited.</param>
    private void VisitChildren(Queue<int> pending)
    {
        while (pending.TryDequeue(out var number))
        {
            AddChildren(StoreReading.RequireDictionary(_source, new(number, 0)), number, pending);
        }
    }

    /// <summary>Discovers copied children in their declared reading order.</summary>
    /// <param name="holder">The source element or structure root.</param>
    /// <param name="parent">The parent's source number, or zero for the structure root.</param>
    /// <param name="pending">The traversal queue.</param>
    private void AddChildren(PdfDictionary holder, int parent, Queue<int> pending)
    {
        var raw = holder.GetRaw(KnownName.K);
        if (StoreReading.Resolve(_source, raw).AsArray() is { } kids)
        {
            foreach (var kid in kids.Items)
            {
                Add(kid);
            }
        }
        else
        {
            Add(raw);
        }

        void Add(PdfValue kid)
        {
            var child = kid.AsReference().Number;
            if (_elements.ContainsKey(child) && _parents.TryAdd(child, parent))
            {
                pending.Enqueue(child);
            }
        }
    }

    /// <summary>Copies a structure element.</summary>
    /// <param name="number">The source element number.</param>
    /// <param name="element">The source element.</param>
    /// <param name="parent">The copy's parent.</param>
    /// <returns>The copy.</returns>
    private PdfDictionary CopyElement(int number, PdfDictionary element, PdfObjectId parent)
    {
        var copy = new PdfDictionary(_target, element.Count);
        for (var i = 0; i < element.Count; i++)
        {
            var key = element.GetKeyAt(i);
            if (IsStructural(key))
            {
                continue;
            }

            var value = _importer.Import(element.GetValueAt(i));
            if (!value.IsNull)
            {
                copy.Add(_importer.ImportName(key), value);
            }
        }

        copy.Set(KnownName.P, PdfValue.FromReference(parent));
        var pageNumber = FindPageNumber(element);
        if (_pages.TryGetValue(pageNumber, out var page))
        {
            copy.Set(KnownName.Pg, PdfValue.FromReference(page));
        }

        var kids = CopyKids(number, element, pageNumber);
        if (kids.Count > 0)
        {
            copy.Set(KnownName.K, PdfValue.FromArray(kids));
        }

        return copy;
    }

    /// <summary>Copies an element's kids that belong to the inserted pages or to copied elements.</summary>
    /// <param name="number">The source element number.</param>
    /// <param name="element">The source element.</param>
    /// <param name="pageNumber">The element's source page number.</param>
    /// <returns>The kids.</returns>
    private PdfArray CopyKids(int number, PdfDictionary element, int pageNumber)
    {
        var kids = new PdfArray(_target);
        var source = element.GetRaw(KnownName.K);
        if (StoreReading.Resolve(_source, source).AsArray() is { } array)
        {
            for (var i = 0; i < array.Count; i++)
            {
                AddKid(kids, array.GetRaw(i), pageNumber, number);
            }
        }
        else
        {
            AddKid(kids, source, pageNumber, number);
        }

        return kids;
    }

    /// <summary>Copies one kid: a marked content id, a marked content reference, an object reference or an element.</summary>
    /// <param name="kids">The copied kids.</param>
    /// <param name="kid">The source kid.</param>
    /// <param name="pageNumber">The parent element's source page number.</param>
    /// <param name="parent">The source parent element's number.</param>
    private void AddKid(PdfArray kids, PdfValue kid, int pageNumber, int parent)
    {
        if (kid.IsNumber)
        {
            if (_pages.ContainsKey(pageNumber))
            {
                kids.Add(kid);
            }

            return;
        }

        if (kid.IsReference && _elements.TryGetValue(kid.AsReference().Number, out var element))
        {
            if (_parents[kid.AsReference().Number] == parent)
            {
                kids.Add(PdfValue.FromReference(element));
            }

            return;
        }

        if (StoreReading.Resolve(_source, kid).AsDictionary() is { } reference)
        {
            AddReferenceKid(kids, reference, pageNumber);
        }
    }

    /// <summary>Copies a marked content or object reference when its page was inserted.</summary>
    /// <param name="kids">The copied kids.</param>
    /// <param name="kid">The source reference dictionary.</param>
    /// <param name="pageNumber">The parent element's source page number.</param>
    private void AddReferenceKid(PdfArray kids, PdfDictionary kid, int pageNumber)
    {
        var own = kid.GetRaw(KnownName.Pg).AsReference();
        if (!_pages.TryGetValue(own.IsValid ? own.Number : pageNumber, out var targetPage) || !IsReference(kid))
        {
            return;
        }

        var copy = new PdfDictionary(_target, kid.Count);
        copy.Set(KnownName.Type, kid.Get(KnownName.Type));
        copy.Set(KnownName.Pg, PdfValue.FromReference(targetPage));
        foreach (var key in ReferenceKeys)
        {
            if (kid.GetRaw(key) is { IsNull: false } value)
            {
                copy.Set(key, _importer.Import(value));
            }
        }

        kids.Add(PdfValue.FromDictionary(copy));
    }

    /// <summary>Adds the source role map or class map entries the target lacks.</summary>
    /// <param name="root">The target root being rewritten.</param>
    /// <param name="key">/RoleMap or /ClassMap.</param>
    private void MergeMap(PdfDictionary root, KnownName key)
    {
        if (_sourceRoot.GetDictionary(key) is not { } sourceMap)
        {
            return;
        }

        var merged = root.GetDictionary(key) is { } targetMap ? targetMap.Clone() : new PdfDictionary(_target);
        for (var i = 0; i < sourceMap.Count; i++)
        {
            var name = _importer.ImportName(sourceMap.GetKeyAt(i));
            if (!merged.ContainsKey(name))
            {
                merged.Add(name, _importer.Import(sourceMap.GetValueAt(i)));
            }
        }

        root.Set(key, PdfValue.FromDictionary(merged));
    }

    /// <summary>The source and target structure roots.</summary>
    /// <param name="SourceRoot">The source <c>/StructTreeRoot</c>.</param>
    /// <param name="TargetRootId">The target <c>/StructTreeRoot</c> object.</param>
    [DebuggerDisplay("StructureRoots: {TargetRootId}")]
    private readonly record struct StructureRoots(PdfDictionary SourceRoot, PdfObjectId TargetRootId);

    /// <summary>The owners of one page's marked content.</summary>
    /// <param name="PageIndex">The page's position in the inserted pages.</param>
    /// <param name="Owners">The source parent tree entry: an owner per marked content id.</param>
    [DebuggerDisplay("OwnerList: page {PageIndex}")]
    private readonly record struct OwnerList(int PageIndex, PdfArray Owners);

    /// <summary>The owner of one annotation.</summary>
    /// <param name="Number">The annotation's source object number.</param>
    /// <param name="Owner">The element that owns it.</param>
    [DebuggerDisplay("AnnotationOwner: {Number}")]
    private readonly record struct AnnotationOwner(int Number, PdfObjectId Owner);
}
