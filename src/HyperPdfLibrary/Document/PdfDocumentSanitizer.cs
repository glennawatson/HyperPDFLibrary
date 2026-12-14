// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperPdfLibrary.Conformance;
using HyperPdfLibrary.Editing;
using HyperPdfLibrary.Objects;

namespace HyperPdfLibrary.Document;

/// <summary>Takes hidden information out of a document before it is shared: descriptive metadata, scripts, embedded files and comments. The change is one undo step.</summary>
public static class PdfDocumentSanitizer
{
    /// <summary>The descriptive metadata of a document with every text field cleared.</summary>
    private static readonly PdfMetadataEdit Cleared = new()
    {
        Title = string.Empty,
        Author = string.Empty,
        Subject = string.Empty,
        Keywords = string.Empty,
        Creator = string.Empty,
        Producer = string.Empty,
    };

    /// <summary>Takes the chosen things out of a document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="options">What to take out.</param>
    /// <returns>What was taken out.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static PdfSanitizeReport Sanitize(PdfDocument document, PdfSanitizeOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        var tally = new SanitizeTally();
        PdfDocumentEditing.RunEdit(
            document,
            "Remove hidden information",
            PdfChangeKinds.PageChanges | PdfChangeKinds.Metadata | PdfChangeKinds.Annotations,
            new SanitizeEdit(document, options, tally),
            Run);
        return new(tally.Scripts, tally.Attachments, tally.Comments, options.Metadata);
    }

    /// <summary>Tells whether an action runs a script.</summary>
    /// <param name="action">The action, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when it is a JavaScript action.</returns>
    private static bool IsScript(PdfDictionary? action) => action?.IsName(KnownName.S, KnownName.JavaScript) == true;

    /// <summary>Takes the actions that run scripts out of a dictionary: its action, and the ones among its triggers.</summary>
    /// <param name="owner">The catalog, page, link or form field.</param>
    /// <param name="tally">Counts what is removed.</param>
    /// <returns>Whether the owner changed.</returns>
    private static bool StripScripts(PdfDictionary owner, SanitizeTally tally)
    {
        var removedAction = IsScript(owner.GetDictionary(KnownName.A));
        if (removedAction)
        {
            _ = owner.Remove(KnownName.A);
            tally.Scripts++;
        }

        if (owner.GetDictionary(KnownName.AA) is not { } triggers)
        {
            return removedAction;
        }

        PdfDictionary? kept = null;
        for (var i = 0; i < triggers.Count; i++)
        {
            var key = triggers.GetKeyAt(i);
            if (!IsScript(triggers.GetDictionary(key)))
            {
                continue;
            }

            kept ??= triggers.Clone();
            _ = kept.Remove(key);
            tally.Scripts++;
        }

        if (kept is { Count: > 0 })
        {
            owner.Set(KnownName.AA, PdfValue.FromDictionary(kept));
        }
        else if (kept is null && triggers.Count > 0)
        {
            return removedAction;
        }
        else
        {
            _ = owner.Remove(KnownName.AA);
        }

        return true;
    }

    /// <summary>Does the whole pass inside the open transaction.</summary>
    /// <param name="transaction">The transaction.</param>
    /// <param name="edit">The document, the options and the tally.</param>
    private static void Run(PdfEditTransaction transaction, SanitizeEdit edit)
    {
        var document = edit.Document;
        if (edit.Options.Attachments)
        {
            edit.Tally.Attachments += PdfDocumentAttachments.GetAttachments(document).Count;
        }

        if (edit.Options.Scripts)
        {
            edit.Tally.Scripts += PdfDocumentActions.GetDocumentScripts(document).Length;
        }

        SanitizeCatalog(transaction, edit);
        List<PdfPageSlot>? direct = null;
        for (var index = 0; index < document.PageCount; index++)
        {
            SanitizePage(transaction, PdfDocumentPages.GetPage(document, index), edit, ref direct);
        }

        PdfDocumentPageOperations.FinishEdited(document, transaction, direct);
        if (edit.Options.Metadata)
        {
            PdfDocumentMetadataEditing.SetMetadata(document, Cleared);
        }
    }

    /// <summary>Takes what the options name out of the catalog: scripts, embedded files and application data.</summary>
    /// <param name="transaction">The transaction.</param>
    /// <param name="edit">The document, the options and the tally.</param>
    private static void SanitizeCatalog(PdfEditTransaction transaction, SanitizeEdit edit)
    {
        var document = edit.Document;
        var options = edit.Options;
        var catalog = document.Catalog.Clone();
        if (options.Scripts)
        {
            _ = StripScripts(catalog, edit.Tally);
            if (IsScript(catalog.GetDictionary(KnownName.OpenAction)))
            {
                _ = catalog.Remove(KnownName.OpenAction);
                edit.Tally.Scripts++;
            }
        }

        StripNames(catalog, options);

        // PDF/A-4 keeps the modification date in /Info only when the catalog has /PieceInfo, so that conformance claim decides.
        if (options.Metadata && PdfDocumentMetadata.GetXmp(document)?.PdfAPart != PdfAClaim.Part4)
        {
            _ = catalog.Remove(KnownName.PieceInfo);
        }

        PdfPageTreeWriter.ReplaceCatalog(transaction, document.Objects, catalog);
    }

    /// <summary>Takes the script and embedded file name trees out of the catalog's names.</summary>
    /// <param name="catalog">The copy of the catalog being changed.</param>
    /// <param name="options">What to take out.</param>
    private static void StripNames(PdfDictionary catalog, PdfSanitizeOptions options)
    {
        if (catalog.GetDictionary(KnownName.Names)?.Clone() is { } names)
        {
            _ = options.Scripts && names.Remove(KnownName.JavaScript);
            _ = options.Attachments && names.Remove(KnownName.EmbeddedFiles);
            catalog.Set(KnownName.Names, PdfValue.FromDictionary(names));
        }

        if (options.Attachments)
        {
            _ = catalog.Remove(KnownName.AF);
        }
    }

    /// <summary>Takes what the options name out of a page and its notes.</summary>
    /// <param name="transaction">The transaction that owns the edited objects.</param>
    /// <param name="page">The page.</param>
    /// <param name="edit">The document, the options and the tally.</param>
    /// <param name="direct">Page slots for any inline pages changed.</param>
    private static void SanitizePage(PdfEditTransaction transaction, PdfPage page, SanitizeEdit edit, ref List<PdfPageSlot>? direct)
    {
        var dictionary = PdfDocumentPageOperations.CloneForEdit(transaction, page);
        var changed = edit.Options.Scripts && StripScripts(dictionary, edit.Tally);
        changed |= edit.Options.Metadata && dictionary.Remove(KnownName.PieceInfo);
        changed |= SanitizeAnnotations(transaction, dictionary, edit);
        if (changed)
        {
            PdfDocumentPageOperations.StoreEdited(edit.Document, transaction, page, dictionary, ref direct);
        }
    }

    /// <summary>Edits the page's notes without replacing an unchanged annotation array.</summary>
    /// <param name="transaction">The transaction holding the changes.</param>
    /// <param name="page">The editable page dictionary.</param>
    /// <param name="edit">The document, options and removal counts.</param>
    /// <returns>Whether the page's direct annotations entry changed.</returns>
    private static bool SanitizeAnnotations(PdfEditTransaction transaction, PdfDictionary page, SanitizeEdit edit)
    {
        if (page.GetArray(KnownName.Annots) is not { } notes)
        {
            return false;
        }

        var copy = notes.Clone();
        var changed = false;
        for (var i = copy.Count - 1; i >= 0; i--)
        {
            if (copy.GetDictionary(i) is { } note)
            {
                changed |= SanitizeNote(transaction, copy, i, note, edit);
            }
        }

        if (!changed)
        {
            return false;
        }

        var raw = page.GetRaw(KnownName.Annots);
        if (raw.IsReference)
        {
            transaction.Replace(raw.AsReference(), PdfValue.FromArray(copy));
            return false;
        }

        page.Set(KnownName.Annots, PdfValue.FromArray(copy));
        return true;
    }

    /// <summary>Removes a note when the options ask for it, or takes the scripts out of it.</summary>
    /// <param name="transaction">The transaction that owns the edited objects.</param>
    /// <param name="notes">The editable copy of the annotation array.</param>
    /// <param name="index">The note's place on the page.</param>
    /// <param name="note">The note.</param>
    /// <param name="edit">The document, the options and the tally.</param>
    /// <returns>Whether the containing array changed.</returns>
    private static bool SanitizeNote(PdfEditTransaction transaction, PdfArray notes, int index, PdfDictionary note, SanitizeEdit edit)
    {
        var subtype = note.GetName(KnownName.Subtype);
        if (edit.Options.Attachments && subtype.Is(KnownName.FileAttachment))
        {
            notes.RemoveAt(index);
            edit.Tally.Attachments++;
            return true;
        }

        var markup = !subtype.Is(KnownName.Link) && !subtype.Is(KnownName.Widget);
        if (edit.Options.Comments && markup)
        {
            notes.RemoveAt(index);
            edit.Tally.Comments++;
            return true;
        }

        if (!edit.Options.Scripts)
        {
            return false;
        }

        var copy = note.Clone();
        if (!StripScripts(copy, edit.Tally))
        {
            return false;
        }

        var raw = notes.GetRaw(index);
        if (raw.IsReference)
        {
            transaction.Replace(raw.AsReference(), PdfValue.FromDictionary(copy));
            return false;
        }

        notes.SetAt(index, PdfValue.FromDictionary(copy));
        return true;
    }

    /// <summary>The state of one sanitising pass.</summary>
    /// <param name="Document">The document.</param>
    /// <param name="Options">What to take out.</param>
    /// <param name="Tally">Counts what is taken out.</param>
    private sealed record SanitizeEdit(PdfDocument Document, PdfSanitizeOptions Options, SanitizeTally Tally);
}
