// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using HyperPdfLibrary.Document;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Editing;

/// <summary>Adds, changes and removes embedded files in the <c>/EmbeddedFiles</c> name tree.</summary>
internal static class PdfAttachmentEditing
{
    /// <summary>Embeds a file and lists it in the name tree, and in the catalog's <c>/AF</c> when the PDF/A level asks for it.</summary>
    /// <param name="edits">The edits.</param>
    /// <param name="document">The document.</param>
    /// <param name="spec">The file.</param>
    /// <param name="cancellationToken">Cancels a rebuild of the name tree.</param>
    /// <returns>The file specification's object.</returns>
    /// <exception cref="ArgumentException">The name is empty or already used, or the MIME type is not valid.</exception>
    internal static PdfObjectId Add(PdfObjectEdits edits, PdfDocument document, PdfAttachmentSpec spec, CancellationToken cancellationToken)
    {
        var key = PdfValue.FromString(PdfText.Encode(spec.Name, document.Objects.Version));
        if (Find(edits, document, spec.Name, out _) is not null)
        {
            throw new ArgumentException($"The document already has an attached file named '{spec.Name}'.", nameof(spec));
        }

        var needsAssociation = PdfEditConformance.NeedsAssociatedFile(document);
        var id = PdfEmbeddedFileWriter.Create(edits, document, spec, needsAssociation);
        PdfNameTreeEditing.Set(edits, PdfDocumentNameTrees.GetKey(document.Objects, PdfNameTreeKind.EmbeddedFiles), key, PdfValue.FromReference(id), cancellationToken);
        if (needsAssociation)
        {
            AddAssociation(edits, id);
        }

        return id;
    }

    /// <summary>Removes a file from the name tree, and deletes it unless something else still uses it.</summary>
    /// <param name="edits">The edits.</param>
    /// <param name="document">The document.</param>
    /// <param name="key">The attachment's name in the name tree.</param>
    /// <param name="cancellationToken">Cancels a rebuild of the name tree.</param>
    /// <returns><see langword="true"/> when the document had the attachment.</returns>
    internal static bool Remove(PdfObjectEdits edits, PdfDocument document, string key, CancellationToken cancellationToken)
    {
        if (Find(edits, document, key, out var rawKey) is not { } attachment)
        {
            return false;
        }

        var tree = PdfDocumentNameTrees.GetKey(document.Objects, PdfNameTreeKind.EmbeddedFiles);
        _ = PdfNameTreeEditing.Remove(edits, tree, rawKey, cancellationToken);
        if (attachment.Id.IsValid)
        {
            RemoveAssociation(edits, attachment.Id);
            DeleteUnlessUsed(edits, attachment.Id, default, cancellationToken);
        }

        return true;
    }

    /// <summary>Changes an embedded file.</summary>
    /// <param name="edits">The edits.</param>
    /// <param name="document">The document.</param>
    /// <param name="key">The attachment's name in the name tree.</param>
    /// <param name="change">The changes.</param>
    /// <param name="cancellationToken">Cancels a rebuild of the name tree.</param>
    /// <returns><see langword="true"/> when the document had the attachment.</returns>
    /// <exception cref="ArgumentException">The new name is empty or already used, or the MIME type is not valid.</exception>
    /// <exception cref="InvalidOperationException">The attachment's file specification is not an object of its own, so it cannot be changed in place.</exception>
    internal static bool Update(PdfObjectEdits edits, PdfDocument document, string key, PdfAttachmentChange change, CancellationToken cancellationToken)
    {
        if (Find(edits, document, key, out var rawKey) is not { } attachment)
        {
            return false;
        }

        if (edits.Edit(attachment.Id) is not { } filespec)
        {
            throw new InvalidOperationException("The attached file is stored inside the name tree and cannot be changed. Remove it and attach it again.");
        }

        var store = document.Objects;
        var newName = string.Equals(change.Name, key, StringComparison.Ordinal) ? null : change.Name;
        if (newName is not null)
        {
            ValidateNewName(edits, document, newName);
        }

        PdfEmbeddedFileWriter.SetDescription(filespec, change.Description, store.Version);
        PdfEmbeddedFileWriter.SetRelationship(store, filespec, change.Relationship);
        UpdateStream(edits, document, attachment, change, cancellationToken);
        if (newName is not null)
        {
            Rename(edits, document, attachment.Id, rawKey, newName, cancellationToken);
        }

        return true;
    }

    /// <summary>Deletes the detached specification, embedded streams and appearance only if the rest of the document cannot reach them.</summary>
    /// <param name="edits">The edits.</param>
    /// <param name="id">The file specification.</param>
    /// <param name="appearance">The detached annotation's normal appearance, if any.</param>
    /// <param name="cancellationToken">Cancels the reachability check.</param>
    internal static void DeleteUnlessUsed(PdfObjectEdits edits, PdfObjectId id, PdfObjectId appearance, CancellationToken cancellationToken)
    {
        var candidates = new HashSet<PdfObjectId> { id, appearance };
        var files = edits.Peek(id)?.GetDictionary(KnownName.EF);
        for (var i = 0; files is not null && i < files.Count; i++)
        {
            _ = candidates.Add(files.GetValueAt(i).AsReference());
        }

        edits.Flush();
        var reached = PdfObjectReachability.FromTrailer(edits.Store, cancellationToken);
        foreach (var candidate in candidates)
        {
            if (!candidate.IsValid || reached.Contains(candidate.Number))
            {
                continue;
            }

            edits.Delete(candidate);
        }
    }

    /// <summary>Finds an attachment by its name in the name tree.</summary>
    /// <param name="edits">The current edits to the tree.</param>
    /// <param name="document">The document.</param>
    /// <param name="key">The name.</param>
    /// <param name="rawKey">Receives the original key: name trees compare encoded bytes, not decoded text.</param>
    /// <returns>The attachment, or <see langword="null"/>.</returns>
    private static PdfAttachment? Find(PdfObjectEdits edits, PdfDocument document, string key, out PdfValue rawKey)
    {
        var entries = PdfNameTreeEditing.Read(edits, KnownName.EmbeddedFiles);
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (PdfText.Decode(entry.Key.AsStringBytes()) != key)
            {
                continue;
            }

            rawKey = entry.Key;
            return PdfDocumentAttachments.ReadAttachment(document, i, entry);
        }

        rawKey = default;
        return null;
    }

    /// <summary>Changes the MIME type, dates and bytes of the embedded file stream, when the change touches them.</summary>
    /// <param name="edits">The edits.</param>
    /// <param name="document">The document.</param>
    /// <param name="attachment">The attachment.</param>
    /// <param name="change">The changes.</param>
    /// <param name="cancellationToken">Cancels decoding or checking for other references to the old stream.</param>
    private static void UpdateStream(PdfObjectEdits edits, PdfDocument document, PdfAttachment attachment, PdfAttachmentChange change, CancellationToken cancellationToken)
    {
        if (!TouchesStream(change) || attachment.Data is not { } current)
        {
            return;
        }

        var bytes = change.Data is { } data ? data.ToArray() : current.DecodeToArray(cancellationToken);
        var modified = change.Modified ?? (change.Data is null ? attachment.Modified : TimeProvider.System.GetUtcNow());
        var mime = ResolveMime(document, change.MimeType ?? attachment.MimeType);
        var stream = PdfEmbeddedFileWriter.CreateStream(document.Objects, bytes, mime, change.Created ?? attachment.Created, modified, true);
        ReplaceEmbeddedStream(edits, edits.RequireEdit(attachment.Id), stream, cancellationToken);
    }

    /// <summary>Redirects aliases in this specification without overwriting a stream another specification uses.</summary>
    /// <param name="edits">The pending edits.</param>
    /// <param name="filespec">The editable file specification.</param>
    /// <param name="stream">The replacement stream.</param>
    /// <param name="cancellationToken">Cancels the reachability check.</param>
    private static void ReplaceEmbeddedStream(PdfObjectEdits edits, PdfDictionary filespec, PdfStream stream, CancellationToken cancellationToken)
    {
        var files = filespec.RequireDictionary(KnownName.EF).Clone();
        var old = files.GetStream(KnownName.UF) is null ? files.GetRaw(KnownName.F) : files.GetRaw(KnownName.UF);
        var replacement = PdfValue.FromReference(edits.Transaction.Add(PdfValue.FromStream(stream)));
        for (var i = 0; i < files.Count; i++)
        {
            if (files.GetValueAt(i) != old)
            {
                continue;
            }

            files.Set(files.GetKeyAt(i), replacement);
        }

        filespec.Set(KnownName.EF, PdfValue.FromDictionary(files));
        edits.Flush();
        var id = old.AsReference();
        if (!id.IsValid || PdfObjectReachability.FromTrailer(edits.Store, cancellationToken).Contains(id.Number))
        {
            return;
        }

        edits.Delete(id);
    }

    /// <summary>Supplies a MIME type when the document's archival level requires one.</summary>
    /// <param name="document">The document containing the stream.</param>
    /// <param name="mime">The proposed MIME type, or the original type when unchanged.</param>
    /// <returns>The type to write, or an empty string if none is required.</returns>
    private static string ResolveMime(PdfDocument document, string? mime)
    {
        if (!string.IsNullOrEmpty(mime))
        {
            return mime;
        }

        return PdfEditConformance.NeedsAssociatedFile(document) ? PdfEmbeddedFileWriter.UnknownMimeType : string.Empty;
    }

    /// <summary>Determines whether a change alters the embedded file stream rather than only the file specification.</summary>
    /// <param name="change">The change.</param>
    /// <returns><see langword="true"/> when it sets the MIME type, a date or the bytes.</returns>
    private static bool TouchesStream(PdfAttachmentChange change) => change.MimeType is not null || change.Created is not null || change.Modified is not null || change.Data is not null;

    /// <summary>Checks the replacement name before writing the replacement stream or altering the name tree.</summary>
    /// <param name="edits">The current edits.</param>
    /// <param name="document">The document.</param>
    /// <param name="name">The new attachment name.</param>
    /// <exception cref="ArgumentException">The name is empty or already used.</exception>
    private static void ValidateNewName(PdfObjectEdits edits, PdfDocument document, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || Find(edits, document, name, out _) is not null)
        {
            throw new ArgumentException($"'{name}' is empty or already the name of another attached file.", nameof(name));
        }
    }

    /// <summary>Lists an attachment under a new name.</summary>
    /// <param name="edits">The edits.</param>
    /// <param name="document">The document.</param>
    /// <param name="id">The attachment's file specification.</param>
    /// <param name="rawKey">The original name tree key.</param>
    /// <param name="name">The new name.</param>
    /// <param name="cancellationToken">Cancels a rebuild of the name tree.</param>
    /// <exception cref="ArgumentException">The name is empty or already used.</exception>
    private static void Rename(PdfObjectEdits edits, PdfDocument document, PdfObjectId id, PdfValue rawKey, string name, CancellationToken cancellationToken)
    {
        var store = document.Objects;
        var tree = PdfDocumentNameTrees.GetKey(store, PdfNameTreeKind.EmbeddedFiles);
        _ = PdfNameTreeEditing.Remove(edits, tree, rawKey, cancellationToken);
        PdfNameTreeEditing.Set(edits, tree, PdfValue.FromString(PdfText.Encode(name, store.Version)), PdfValue.FromReference(id), cancellationToken);
        var filespec = edits.RequireEdit(id);
        filespec.Set(KnownName.F, PdfValue.FromString(Encoding.ASCII.GetBytes(PdfEmbeddedFileWriter.AsciiName(name))));
        filespec.Set(KnownName.UF, PdfValue.FromString(PdfText.Encode(name, store.Version)));
    }

    /// <summary>Lists a file specification in the catalog's <c>/AF</c> array (ISO 32000-2 14.13.2).</summary>
    /// <param name="edits">The edits.</param>
    /// <param name="id">The file specification.</param>
    private static void AddAssociation(PdfObjectEdits edits, PdfObjectId id)
    {
        var catalog = edits.Catalog();
        var key = edits.Store.Names.Intern("AF"u8);
        var list = catalog.GetArray(key)?.Clone() ?? new PdfArray(edits.Store);
        list.Add(PdfValue.FromReference(id));
        catalog.Set(key, PdfValue.FromArray(list));
    }

    /// <summary>Takes a file specification out of the catalog's <c>/AF</c> array.</summary>
    /// <param name="edits">The edits.</param>
    /// <param name="id">The file specification.</param>
    private static void RemoveAssociation(PdfObjectEdits edits, PdfObjectId id)
    {
        var key = edits.Store.Names.Intern("AF"u8);
        if (edits.CatalogForRead.GetArray(key) is not { } list)
        {
            return;
        }

        var kept = new PdfArray(edits.Store, list.Count);
        foreach (var item in list.Items)
        {
            if (!(item.IsReference && item.AsReference().Number == id.Number))
            {
                kept.Add(item);
            }
        }

        if (kept.Count == list.Count)
        {
            return;
        }

        var catalog = edits.Catalog();
        if (kept.Count == 0)
        {
            _ = catalog.Remove(key);
        }
        else
        {
            catalog.Set(key, PdfValue.FromArray(kept));
        }
    }
}
